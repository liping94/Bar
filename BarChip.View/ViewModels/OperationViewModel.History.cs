using System.Collections.ObjectModel;
using BarChip.Common.Models;
using BarChip.Flow.Operation;
using BarChip.View.ViewModels.Operation;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
    private Guid _curveLoaded, _curveRequested;
    private IReadOnlyDictionary<string, IReadOnlyList<OperationCurveSeries>> _historicalCurves = new Dictionary<string, IReadOnlyList<OperationCurveSeries>>();
    private IReadOnlyDictionary<string, IReadOnlyList<OperationCurveSeries>> HistoricalCurves(OperationResultRowViewModel row)
    {
        var id = row.Measurement.Result.Id;
        if (_curveLoaded == id) return _historicalCurves;
        if (_curveRequested != id) { _curveRequested = id; _ = LoadHistoricalCurvesAsync(id); }
        return new Dictionary<string, IReadOnlyList<OperationCurveSeries>>();
    }

    private async Task LoadHistoricalCurvesAsync(Guid id)
    {
        try
        {
            var measurement = await _resultStore.ReadMeasurementAsync(id, true);
            if (_curveRequested != id) return;
            _curveLoaded = id; _historicalCurves = measurement.Curves;
            RefreshCharts();
        }
        catch (Exception ex) { Message = ex.GetBaseException().Message; }
    }

    /// <summary>历史页按轮次分页，读取明细后再读取选中的一颗曲线。</summary>
    [RelayCommand]
    private void OpenHistory()
    {
        PermissionControl.PermissionSession.Current.Demand("Test.Operation.Results");
        var model = new ProductionHistoryViewModel(_resultStore);
        var view = new Views.ProductionHistoryView { DataContext = model };
        var dialog = Dialog.Show(view, "HomePage");
        model.CloseAction = dialog.Close;
    }
}

public sealed partial class ProductionHistoryViewModel(ProductionResultStore store) : Share.Localization.LocalizedBindableBase
{
    public Action? CloseAction { get; set; }
    [RelayCommand] private void Close() => CloseAction?.Invoke();
    public ObservableCollection<BarTestRun> Runs { get; } = new();
    public ObservableCollection<ResultItem> Results { get; } = new();
    public ObservableCollection<OperationChartViewModel> Charts { get; } = new();
    public int Page { get; private set => SetProperty(ref field, value); }
    public string Error { get; private set => SetProperty(ref field, value); } = "";
    public bool Busy { get; private set => SetProperty(ref field, value); }
    public BarTestRun? SelectedRun
    {
        get;
        set { if (SetProperty(ref field, value)) { Results.Clear(); Charts.Clear(); SelectedResult = null; _ = LoadResultsAsync(value); } }
    }
    public ResultItem? SelectedResult
    {
        get;
        set { if (SetProperty(ref field, value)) { Charts.Clear(); _ = LoadCurvesAsync(value); } }
    }
    [RelayCommand] private async Task RefreshAsync() { if (Busy) return; Page = 0; await LoadAsync(); }
    [RelayCommand] private async Task NextAsync() { if (Busy || Runs.Count < 50) return; Page++; await LoadAsync(); }
    [RelayCommand] private async Task PreviousAsync() { if (Busy || Page == 0) return; Page--; await LoadAsync(); }
    private async Task LoadAsync()
    {
        if (Busy) return;
        Busy = true; Error = "";
        try
        {
            var runs = await store.QueryRunsAsync(Page * 50, 50);
            Runs.Clear(); foreach (var run in runs) Runs.Add(run);
            SelectedRun = Runs.FirstOrDefault();
        }
        catch (Exception ex) { Error = ex.GetBaseException().Message; }
        finally { Busy = false; }
    }
    private async Task LoadResultsAsync(BarTestRun? run)
    {
        if (run is null) return;
        try
        {
            var results = await store.ResultsAsync(run.Id);
            if (SelectedRun != run) return;
            Results.Clear(); foreach (var result in results) Results.Add(result);
            SelectedResult = Results.FirstOrDefault();
        }
        catch (Exception ex) { Error = ex.GetBaseException().Message; }
    }
    private async Task LoadCurvesAsync(ResultItem? result)
    {
        if (result is null) return;
        try
        {
            var measurement = await store.ReadMeasurementAsync(result.Id, true);
            if (SelectedResult != result) return;
            // 使用轮次内冻结的条件和曲线样式，历史图表不依赖当前型号。
            var saved = Newtonsoft.Json.Linq.JObject.Parse(SelectedRun!.ConfigurationJson);
            var serializer = Newtonsoft.Json.JsonSerializer.Create(BarChip.Common.Serialization.ConfigurationJson.CreateSettings());
            var conditions = saved["Conditions"]?.ToObject<Conditions.ProcessCondition>(serializer);
            var station = conditions?.StationConditions.SingleOrDefault(s => s.Id == result.StationId);
            var library = saved["Plots"]?[result.StationId.ToString()]?.ToObject<Models.PlotTypeLibrary>(serializer);
            var definitions = station is not null && library is not null
                ? Services.Operation.OperationChartInstances.Create(station, library.Types).ToDictionary(c => c.Key)
                : new Dictionary<string, OperationChartViewModel>();
            foreach (var key in definitions.Keys.Union(measurement.Curves.Keys))
            {
                var chart = definitions.GetValueOrDefault(key) ?? new(key, key, "", "X", "Y");
                chart.HistoricalConfiguration = chart.ConfigurationSnapshot;
                chart.Series = measurement.Curves.GetValueOrDefault(key) ?? Array.Empty<OperationCurveSeries>();
                var progress = measurement.ChartProgress.GetValueOrDefault(key);
                chart.AcquisitionState = progress?.State ?? (chart.HasData ? OperationChartState.Completed : OperationChartState.Skipped);
                chart.AcquisitionError = progress?.Error ?? "";
                chart.IsMeasurementComplete = true;
                Charts.Add(chart);
            }
        }
        catch (Exception ex) { Error = ex.GetBaseException().Message; }
    }
    [RelayCommand] private async Task RetryExportAsync()
    {
        if (SelectedRun is not { } run || Busy) return;
        PermissionControl.PermissionSession.Current.Demand("Test.Operation.Results");
        if (BarChip.Flow.Runtime.RunCoordinator.Shared.IsStopping) return;
        using var cancellation = new CancellationTokenSource();
        using var registration = BarChip.Flow.Runtime.RunCoordinator.Shared.Register(cancellation.Cancel);
        Busy = true; Error = "";
        try
        {
            var path = await store.RetryExportAsync(run.Id, cancellation.Token);
            Growl.Success(new GrowlInfo { Token = "HomePage", Message = $"CSV 已导出：{path}" });
        }
        catch (Exception ex) { Error = ex.GetBaseException().Message; }
        finally { Busy = false; }
    }
}
