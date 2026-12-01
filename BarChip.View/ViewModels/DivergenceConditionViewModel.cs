using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using BarChip.Common.Models.Conditions;
using BarChip.Hardware.Abstractions;
using BarChip.Language;
using BarChip.View.Conditions;
using BarChip.View.Services.Devices;
using Instrument.Models;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public sealed class DivergenceConditionViewModel : SourceRangeConditionViewModel
{
    public DivergenceConditionViewModel(AppContext context, HardwareService hardware) : base(context, hardware)
    {
        WeakEventManager<LangService, EventArgs>.AddHandler(
            LangService.Instance, nameof(LangService.LanguageChanged), OnLanguageChanged);
    }

    public bool HasStation => Station is not null;
    public DivergenceCondition? Parameters { get; private set => SetProperty(ref field, value); }

    public string this[string fieldName] =>
        Parameters?.GetValidationErrors().FirstOrDefault(error => error.Field == fieldName).MessageKey is { } key
            ? LangService.Instance.GetValue(key)
            : "";

    protected override IReadOnlyList<SourceRangeRole> UsedRoles => [SourceRangeRole.Power];

    // 两页共用 LD 加电条件中“功率档位”的仪表来源，各自保存选中的档位。
    protected override StationSourceRole GetSourceRole(SourceRangeRole role) =>
        SourceRangeSelections.GetLivSourceRole(role);

    protected override InstrumentRange? GetRange(SourceRangeRole role) => Parameters?.PowerRange;

    protected override void SetRange(SourceRangeRole role, InstrumentRange range)
    {
        if (Parameters is { } parameters) parameters.PowerRange = range;
    }

    protected override void OnStationChanged(StationCondition? station)
    {
        if (Parameters is { } previous)
            PropertyChangedEventManager.RemoveHandler(previous, OnParametersChanged, "");
        Parameters = station?.DivergenceCondition;
        if (Parameters is { } current)
            PropertyChangedEventManager.AddHandler(current, OnParametersChanged, "");
        RaisePropertyChanged(nameof(HasStation));
        RaisePropertyChanged(Binding.IndexerName);
        RefreshSourceRanges();
    }

    private void OnParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 档位选择由基类通知，时序派生属性只更新控件可用状态。
        if (e.PropertyName is nameof(DivergenceCondition.PowerRange)
            or nameof(DivergenceCondition.IsContinuous) or nameof(DivergenceCondition.IsPulse))
            return;
        RaisePropertyChanged(Binding.IndexerName);
        if (Station is { } station) Context.NotifyStationConfigurationChanged(station.Id);
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RaisePropertyChanged(Binding.IndexerName);
}
