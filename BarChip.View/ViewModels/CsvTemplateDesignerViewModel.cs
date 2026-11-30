using System.IO;
using System.Windows;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.View.Models;
using BarChip.View.Services.Csv;
using BarChip.View.Store;
using CommunityToolkit.Mvvm.Input;
using FileOperation.Csv;
using HandyControl.Controls;
using HandyControl.Data;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Prism.Mvvm;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class CsvTemplateDesignerViewModel : BindableBase, INavigationAware, IPlanConfigurationDraft, IModelDraftCheckpoint
{
    private const string PermissionCode = "Test.Parameters.TemplateCsv";
    private readonly AppContext _context;
    private readonly Stack<string> _undo = new();
    private readonly Stack<string> _redo = new();
    private CsvTemplateCatalog _catalog = new(null);
    private CsvTemplateCatalog _sampleCatalog;
    private CsvTemplateDefinition _definition = new();
    private string _current = "";
    private string _saved = "";
    private string? _editKey;
    private bool _initialized;
    private bool _resetConfirmationOpen;

    public CsvTemplateDesignerViewModel(AppContext context)
    {
        _context = context;
        _sampleCatalog = _catalog;
        _context.RegisterModelDraft(this);
        WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current,
            nameof(PermissionSession.Changed), AccessChanged);
        WeakEventManager<AppContext, StationConfigurationChangedEventArgs>.AddHandler(context,
            nameof(context.StationConfigurationChanged), ConfigurationChanged);
        WeakEventManager<AppContext, EventArgs>.AddHandler(context, nameof(context.StationParticipationChanged), ParticipationChanged);
        WeakEventManager<AppContext, StationRemovedEventArgs>.AddHandler(context,
            nameof(context.StationRemoved), StationRemoved);
        WeakEventManager<LangService, EventArgs>.AddHandler(LangService.Instance,
            nameof(LangService.LanguageChanged), LanguageChanged);

        PreviewSources = Enumerable.Range(0, CsvTemplateCatalog.SampleRoundCount)
            .Select(index => new Csv.CsvWorkspacePreviewSource(index)).ToArray();
        _selectedPreviewSource = PreviewSources[0];
    }

    public bool IsBusy
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
                NotifyState();
        }
    }

    public bool IsLoading => !_initialized && IsBusy;
    public bool HasLoadFailure => !_initialized && !IsBusy && Error.Length > 0;
    public bool CanEdit => _initialized && !IsBusy && PermissionSession.Current.CanAccess(PermissionCode);
    public bool IsDirty => _initialized && _current != _saved;
    public bool HasUnsavedChanges => IsDirty;
    public bool HasError => Error.Length > 0;
    public string Error
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                RaisePropertyChanged(nameof(HasError));
                RaisePropertyChanged(nameof(HasLoadFailure));
            }
        }
    } = "";

    private static string Label(string key) => LangService.Instance.GetValue(key);
    private static string Translate(string message) => LangService.Instance.TranslateMessage(message);

    private void AccessChanged(object? sender, EventArgs e) => NotifyState();
    private void LanguageChanged(object? sender, EventArgs e) => RefreshSources();
    private void ConfigurationChanged(object? sender, StationConfigurationChangedEventArgs e) => SourcesChanged();
    private void ParticipationChanged(object? sender, EventArgs e) => SourcesChanged();
    private void StationRemoved(object? sender, StationRemovedEventArgs e) => SourcesChanged();

    private void SourcesChanged()
    {
        if (!_initialized)
            return;
        if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(new Action(RefreshSources));
        else
            RefreshSources();
    }

    private void NotifyState()
    {
        RaisePropertyChanged(nameof(CanEdit));
        RaisePropertyChanged(nameof(IsDirty));
        RaisePropertyChanged(nameof(HasUnsavedChanges));
        RaisePropertyChanged(nameof(IsLoading));
        RaisePropertyChanged(nameof(HasLoadFailure));
        SaveCommand.NotifyCanExecuteChanged();
        ExportExampleCommand.NotifyCanExecuteChanged();
        CopyCsvCommand.NotifyCanExecuteChanged();
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        ResetCommand.NotifyCanExecuteChanged();
        NotifySelectionCommands();
    }

    [RelayCommand]
    private async Task LoadedAsync()
    {
        if (_initialized || IsBusy || !PermissionSession.Current.CanAccess(PermissionCode))
            return;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            await _context.InitParam;
            _catalog = new CsvTemplateCatalog(_context.Condition, _context.EnabledStations);
            var loaded = await _context.CsvTemplates.LoadForEditingAsync(_catalog);
            _definition = loaded.Definition;
            _definition.CaptureSources(_catalog);
            _current = EditFingerprint();
            _saved = _current;
            _initialized = true;
            _undo.Clear();
            _redo.Clear();
            EndEdit();
            _catalogExpansion.Clear();
            _selectedColumnId = null;
            _headerSelected = true;
            ClosePreamble();
            ClosePreviewData();
            ShowTablePreview();
            SetProperty(ref _selectedPreviewSource, PreviewSources[0], nameof(SelectedPreviewSource));
            RefreshPreviewSource();
            RefreshEditor();
        }
        catch (Exception ex)
        {
            _initialized = false;
            Error = Label("UiTemplateLoadFailed") + Translate(ex.Message);
        }
        finally
        {
            IsBusy = false;
            NotifyState();
        }
    }

    private void RefreshSources()
    {
        if (!_initialized)
            return;
        try
        {
            _catalog = new CsvTemplateCatalog(_context.Condition, _context.EnabledStations);
            _definition.CaptureSources(_catalog);
            RefreshPreviewSource();
            RefreshEditor();
        }
        catch (Exception ex)
        {
            Error = Label("UiFailedToReadCommonSources") + Translate(ex.Message);
            ClearPreview();
            NotifyState();
        }
    }

    // 工位与条件快照由当前测试计划提供。它们不属于可撤销的模板输入。
    private string EditFingerprint()
    {
        var json = _definition.Json();
        json.Remove("stationSnapshots");
        return json.ToString(Formatting.None);
    }

    private void Change(Action<CsvTemplateDefinition> change, string? editKey = null)
    {
        if (!CanEdit)
            return;
        var previous = _definition.Json().ToString(Formatting.None);
        change(_definition);
        var current = EditFingerprint();
        if (current == _current)
            return;
        if (editKey is null || editKey != _editKey)
            _undo.Push(previous);
        _editKey = editKey;
        _current = current;
        _redo.Clear();
        RefreshEditor();
    }

    [RelayCommand]
    private void EndEdit() => _editKey = null;

    private bool CanUndo() => CanEdit && _undo.Count > 0;
    private bool CanRedo() => CanEdit && _redo.Count > 0;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => RestoreHistory(_undo, _redo);

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => RestoreHistory(_redo, _undo);

    private void RestoreHistory(Stack<string> from, Stack<string> to)
    {
        if (!CanEdit || !from.TryPop(out var state))
            return;
        EndEdit();
        to.Push(_definition.Json().ToString(Formatting.None));
        RestoreDefinition(state);
        RefreshEditor();
    }

    private void RestoreDefinition(string json)
    {
        _definition = CsvTemplateDefinition.Parse(JObject.Parse(json));
        _definition.CaptureSources(_catalog);
        _current = EditFingerprint();
    }

    private bool CanReset() => CanEdit && !_resetConfirmationOpen;

    [RelayCommand(CanExecute = nameof(CanReset))]
    private void Reset()
    {
        if (!CanReset())
            return;
        var condition = _context.Condition;
        _resetConfirmationOpen = true;
        ResetCommand.NotifyCanExecuteChanged();
        Growl.Ask(new GrowlInfo
        {
            Message = Label("CsvWorkspaceResetQuery"),
            CancelStr = Label("DbCancel"),
            ConfirmStr = Label("CsvWorkspaceRestoreConfirm"),
            Token = "HomePage",
            ActionBeforeClose = confirmed =>
            {
                _resetConfirmationOpen = false;
                ResetCommand.NotifyCanExecuteChanged();
                if (confirmed && CanEdit && ReferenceEquals(_context.Condition, condition))
                    ResetTemplate();
                return true;
            }
        });
    }

    private void ResetTemplate()
    {
        EndEdit();
        var previous = _definition.Json().ToString(Formatting.None);
        _definition = CsvTemplateDefinition.Create(_catalog);
        _current = EditFingerprint();
        _undo.Push(previous);
        _redo.Clear();
        _selectedColumnId = null;
        _headerSelected = true;
        RefreshEditor();
    }

    private bool CanOutput() => CanEdit && Error.Length == 0 && Preview is not null;

    [RelayCommand(CanExecute = nameof(CanOutput))]
    private async Task SaveAsync()
    {
        try
        {
            await SavePendingAsync();
        }
        catch (Exception ex)
        {
            ShowError(Label("UiSaveFailed") + Translate(ex.Message));
        }
    }

    public async Task SavePendingAsync()
    {
        PermissionSession.Current.Demand(PermissionCode);
        if (!_initialized || IsBusy)
            throw new InvalidOperationException(Label("UiTemplatePageIsNotReady"));

        RefreshSources();
        if (HasError)
            throw new InvalidOperationException(Error);

        var template = _definition.Compile();
        var fingerprint = _current;
        EndEdit();
        IsBusy = true;
        try
        {
            await _context.CsvTemplates.SaveAsync(template);
            _saved = fingerprint;
            ShowInfo(Label("UiTemplateSavedToTheCurrentModel"));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanOutput))]
    private async Task ExportExampleAsync()
    {
        if (!CanOutput())
            return;
        try
        {
            var catalog = _sampleCatalog;
            var template = CreatePreviewDefinition().Compile();
            var dialog = new SaveFileDialog
            {
                Filter = Label("UiCSVFilesCsvCsv"),
                FileName = catalog.SampleInfo.BarId + "-sample.csv"
            };
            if (dialog.ShowDialog() == true)
            {
                await new CsvExport().ExportDocumentAsync(dialog.FileName, template, catalog.DocumentSample, catalog.SampleRecords());
                ShowInfo(Label("UiSampleCSVExported"));
            }
        }
        catch (Exception ex)
        {
            ShowError(Label("UiExportFailed") + Translate(ex.Message));
        }
    }

    [RelayCommand(CanExecute = nameof(CanOutput))]
    private void CopyCsv()
    {
        try
        {
            Clipboard.SetText(CsvText);
            ShowInfo(Label("CsvWorkspaceCopiedCsv"));
        }
        catch (Exception ex)
        {
            ShowError(Translate(ex.Message));
        }
    }

    private static void ShowInfo(string text) => Growl.Info(new GrowlInfo { Message = text, Token = "HomePage" });
    private static void ShowError(string text) => Growl.Error(new GrowlInfo { Message = text, Token = "HomePage" });

    public Task ReloadForModelAsync() => LoadAsync();

    private sealed record Checkpoint(string Json, string Saved, string[] Undo, string[] Redo, bool Initialized);

    public object CaptureDraft() => new Checkpoint(_definition.Json().ToString(Formatting.None), _saved,
        _undo.ToArray(), _redo.ToArray(), _initialized);

    public void RestoreDraft(object checkpoint)
    {
        var state = (Checkpoint)checkpoint;
        _initialized = state.Initialized;
        _catalog = new CsvTemplateCatalog(_context.Condition, _context.EnabledStations);
        RestoreDefinition(state.Json);
        _saved = state.Saved;
        _undo.Clear();
        foreach (var item in Enumerable.Reverse(state.Undo))
            _undo.Push(item);
        _redo.Clear();
        foreach (var item in Enumerable.Reverse(state.Redo))
            _redo.Push(item);
        EndEdit();
        RefreshPreviewSource();
        RefreshEditor();
    }

    public bool IsNavigationTarget(NavigationContext context) => true;

    public void OnNavigatedTo(NavigationContext context) => RefreshSources();

    public void OnNavigatedFrom(NavigationContext context)
    {
        ClosePreamble();
        ClosePreviewData();
        EndEdit();
    }
}
