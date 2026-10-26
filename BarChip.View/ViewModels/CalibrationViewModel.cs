using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using BarChip.View.Conditions;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using Prism.Mvvm;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public enum CalibrationRange { Key, Compensation, All }

public partial class CalibrationViewModel : BindableBase, IModelDraft
{
    private readonly AppContext _context;
    private readonly Dispatcher _dispatcher;
    private ObservableCollection<StationCondition>? _source;
    private CalibrationStationEditor? _selected;
    private string _search = "", _messageKey = "";
    private bool _busy, _deviationFirst, _benchOpen = true, _synchronizing, _initialized;
    private CalibrationRange _range;

    public CalibrationViewModel(AppContext context)
    {
        _context = context; _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        StationsView = new ListCollectionView(Stations) { Filter = Match };
        context.RegisterModelDraft(this);
        WeakEventManager<AppContext, ActiveModelChangedEventArgs>.AddHandler(context, nameof(context.ActiveModelChanged), ModelChanged);
        WeakEventManager<AppContext, StationConfigurationChangedEventArgs>.AddHandler(context, nameof(context.StationConfigurationChanged), StationConfigurationChanged);
    }
    public ObservableCollection<CalibrationStationEditor> Stations { get; } = new();
    public ListCollectionView StationsView { get; }
    public CalibrationStationEditor? SelectedStation
    {
        get => _selected;
        set { if (SetProperty(ref _selected, value)) { MessageKey = ""; NotifyState(); } }
    }
    public string Search { get => _search; set { if (SetProperty(ref _search, value)) RefreshFilter(); } }
    public bool DeviationFirst { get => _deviationFirst; set { if (SetProperty(ref _deviationFirst, value)) RefreshFilter(); } }
    public bool IsBusy { get => _busy; private set { if (SetProperty(ref _busy, value)) NotifyState(); } }
    public bool CanEdit => _initialized && !IsBusy;
    public bool HasStations => Stations.Count > 0;
    public int WavelengthColumnCount => Stations.Select(s => s.Wavelengths.Count).DefaultIfEmpty(0).Max();
    public bool HasVisibleStations => !StationsView.IsEmpty;
    public bool HasSelection => SelectedStation is not null;
    public bool IsWorkbenchOpen { get => _benchOpen; set { if (SetProperty(ref _benchOpen, value)) RaisePropertyChanged(nameof(ShowWorkbench)); } }
    public bool ShowWorkbench => IsWorkbenchOpen && HasSelection;
    public CalibrationRange Range
    {
        get => _range;
        private set
        {
            if (!SetProperty(ref _range, value)) return;
            foreach (var name in new[] { nameof(IsKeyRange), nameof(IsCompensationRange), nameof(IsAllRange) }) RaisePropertyChanged(name);
        }
    }
    public bool IsKeyRange => Range == CalibrationRange.Key;
    public bool IsCompensationRange => Range == CalibrationRange.Compensation;
    public bool IsAllRange => Range == CalibrationRange.All;
    public string MessageKey { get => _messageKey; private set { if (SetProperty(ref _messageKey, value)) RaisePropertyChanged(nameof(HasMessage)); } }
    public bool HasMessage => MessageKey.Length > 0;
    public bool IsError { get; private set => SetProperty(ref field, value); }
    public string ErrorDetail { get; private set => SetProperty(ref field, value); } = "";
    public bool HasUnsavedChanges => Stations.Any(s => s.IsDirty);
    private bool CanSave => CanEdit && SelectedStation?.IsDirty == true;
    private bool CanGenerate => CanEdit && SelectedStation is not null;

    public async Task InitializeAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await _context.InitParam; AttachSource(); _initialized = true; MessageKey = ""; }
        catch (Exception ex) { ShowMessage("CalLoadError", true, ex.Message); }
        finally { IsBusy = false; }
    }
    [RelayCommand]
    private async Task RetryAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try { await _context.RetryInitializationAsync(); AttachSource(); _initialized = true; MessageKey = ""; }
        catch (Exception ex) { ShowMessage("CalLoadError", true, ex.Message); }
        finally { IsBusy = false; }
    }
    private void AttachSource()
    {
        var source = _context.Condition?.StationConditions;
        if (!ReferenceEquals(source, _source))
        {
            if (_source is not null) CollectionChangedEventManager.RemoveHandler(_source, StationsChanged);
            foreach (var item in Stations) item.Dispose();
            Stations.Clear(); SelectedStation = null; _source = source;
            if (_source is not null) CollectionChangedEventManager.AddHandler(_source, StationsChanged);
        }
        SynchronizeStations();
    }
    private void StationsChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (!_dispatcher.CheckAccess()) { _dispatcher.InvokeAsync(SynchronizeStations); return; }
        SynchronizeStations();
    }
    private void SynchronizeStations()
    {
        var selectedId = SelectedStation?.Id; _synchronizing = true;
        try
        {
            var desired = _source?.ToArray() ?? Array.Empty<StationCondition>();
            foreach (var stale in Stations.Where(row => !desired.Contains(row.Station)).ToArray()) { stale.Dispose(); Stations.Remove(stale); }
            for (var i = 0; i < desired.Length; i++)
            {
                var item = Stations.FirstOrDefault(row => ReferenceEquals(row.Station, desired[i]));
                if (item is null) Stations.Insert(i, new(desired[i], EditorChanged));
                else { if (Stations.IndexOf(item) != i) Stations.Move(Stations.IndexOf(item), i); item.RefreshSpectralPoints(); }
            }
            SelectedStation = Stations.FirstOrDefault(s => s.Id == selectedId) ?? Stations.FirstOrDefault();
        }
        finally { _synchronizing = false; }
        RefreshFilter(); NotifyState();
    }
    private void ModelChanged(object? sender, ActiveModelChangedEventArgs e) => AttachSource();
    private void StationConfigurationChanged(object? sender, StationConfigurationChangedEventArgs e)
        => Stations.FirstOrDefault(s => s.Id == e.StationId)?.RefreshSpectralPoints();
    private bool Match(object item) => item is CalibrationStationEditor row && (string.IsNullOrWhiteSpace(Search) ||
        row.Name.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase) || row.Prefix.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase));
    private void RefreshFilter()
    {
        if (_synchronizing) return;
        var selected = SelectedStation;
        using (StationsView.DeferRefresh()) { StationsView.CustomSort = DeviationFirst ? new DeviationComparer() : null; }
        StationsView.Refresh();
        if (selected is not null && Stations.Contains(selected)) SelectedStation = selected;
        RaisePropertyChanged(nameof(HasVisibleStations));
    }
    private sealed class DeviationComparer : IComparer
    {
        public int Compare(object? x, object? y)
        {
            var a = (CalibrationStationEditor)x!; var b = (CalibrationStationEditor)y!;
            var comparison = (b.MaximumDeviation is { } bv ? Math.Abs(bv) : -1).CompareTo(a.MaximumDeviation is { } av ? Math.Abs(av) : -1);
            return comparison != 0 ? comparison : (a.Station.Info?.Index ?? 0).CompareTo(b.Station.Info?.Index ?? 0);
        }
    }
    private void EditorChanged()
    {
        if (_synchronizing) return;
        MessageKey = ""; NotifyState();
    }
    private void NotifyState()
    {
        foreach (var name in new[] { nameof(CanEdit), nameof(HasSelection), nameof(HasStations), nameof(ShowWorkbench), nameof(HasUnsavedChanges), nameof(WavelengthColumnCount) }) RaisePropertyChanged(name);
        SaveCommand.NotifyCanExecuteChanged(); GenerateCommand.NotifyCanExecuteChanged();
    }
    private void ShowMessage(string key, bool error = false, string detail = "") { IsError = error; ErrorDetail = detail; MessageKey = key; }
    [RelayCommand]
    private void SetRange(string range)
    {
        if (!Enum.TryParse<CalibrationRange>(range, out var value)) return;
        Range = value; if (value == CalibrationRange.All) IsWorkbenchOpen = false;
    }
    [RelayCommand]
    private void ToggleWorkbench()
    {
        IsWorkbenchOpen = !IsWorkbenchOpen;
        if (IsWorkbenchOpen && IsAllRange) Range = CalibrationRange.Key;
    }
    [RelayCommand]
    private void OpenStation() => IsWorkbenchOpen = true;
    [RelayCommand]
    private void ClearSearch() => Search = "";
    [RelayCommand(CanExecute = nameof(CanGenerate))]
    private void Generate()
    {
        var error = SelectedStation!.Generate();
        if (error is not null) { ShowMessage(error, true); return; }
        MessageKey = "";
    }
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        try { await SaveEditorsAsync(new[] { SelectedStation! }); }
        catch (Exception) { /* The draft and localized error are retained by SaveEditorsAsync. */ }
    }
    public Task SavePendingAsync() => SaveEditorsAsync(Stations.Where(s => s.IsDirty).ToArray());
    private async Task SaveEditorsAsync(IReadOnlyList<CalibrationStationEditor> editors)
    {
        if (editors.Count == 0) return;
        if (IsBusy) throw new InvalidOperationException("Calibration save is already in progress.");
        foreach (var editor in editors)
        {
            if (editor.Validate() is not { } error) continue;
            SelectedStation = editor; IsWorkbenchOpen = true; ShowMessage(error, true);
            throw new InvalidOperationException(error);
        }
        IsBusy = true;
        var original = editors.ToDictionary(e => e, e => e.Station.Calibration);
        try
        {
            foreach (var editor in editors)
            {
                var snapshot = editor.Snapshot(); snapshot.SavedAt = DateTimeOffset.UtcNow; editor.Station.Calibration = snapshot;
            }
            if (!await _context.SaveAsync()) throw new IOException("Calibration parameters could not be saved.");
            foreach (var editor in editors) { editor.Accept(editor.Station.Calibration); _context.NotifyStationConfigurationChanged(editor.Id); }
            RefreshFilter(); MessageKey = "";
        }
        catch (Exception ex)
        {
            foreach (var item in original) item.Key.Station.Calibration = item.Value;
            ShowMessage("CalSaveError", true, ex.Message); throw;
        }
        finally { IsBusy = false; }
    }
    public Task ReloadForModelAsync()
    {
        if (_dispatcher.CheckAccess()) { AttachSource(); MessageKey = ""; return Task.CompletedTask; }
        return _dispatcher.InvokeAsync(() => { AttachSource(); MessageKey = ""; }).Task;
    }
}
