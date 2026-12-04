using BarChip.Common.Models.Conditions;
using BarChip.Hardware.Abstractions;
using BarChip.View.Conditions;
using Instrument.Models;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Services.Devices;

/// <summary>
/// 同步当前型号的全部工位；只使用已发布的硬件配置，不依赖条件页面是否打开。
/// </summary>
internal sealed class SourceRangeSynchronizationService
{
    private readonly AppContext _context;
    /// <summary>
    /// 硬件访问服务。
    /// </summary>
    internal HardwareService Hardware { get; }
    /// <summary>
    /// 是否正在同步配置。
    /// </summary>
    internal bool IsSynchronizing { get; private set; }

    /// <summary>
    /// 初始化 SourceRangeSynchronizationService 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    /// <param name="hardware">硬件访问服务。</param>
    internal SourceRangeSynchronizationService(AppContext context, HardwareService hardware)
    {
        _context = context;
        Hardware = hardware;
        hardware.CatalogChanged += CatalogChanged;
    }

    /// <summary>
    /// 在设备目录变化后同步相关配置。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void CatalogChanged(object? sender, EventArgs e) => SynchronizeAll();

    /// <summary>
    /// 同步配置与当前来源的有效状态。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    internal Task SynchronizeAsync() => Hardware.OnUiAsync(() =>
    {
        SynchronizeAll();
        return Task.FromResult(true);
    });

    /// <summary>
    /// 同步所有工位使用的源表档位引用。
    /// </summary>
    internal void SynchronizeAll()
    {
        if (IsSynchronizing || !Hardware.IsCatalogLoaded || !_context.ParametersLoaded) return;
        foreach (var station in _context.Condition?.StationConditions.ToArray() ?? Array.Empty<StationCondition>())
            if (Synchronize(station)) _context.NotifyStationConfigurationChanged(station.Id);
    }

    /// <summary>
    /// 协调工位条件与当前设备档位，返回是否发生引用变化。
    /// </summary>
    /// <param name="station">工位。</param>
    /// <returns>档位引用或显示文本发生变化时为 true，否则为 false。</returns>
    internal bool Synchronize(StationCondition station)
    {
        if (IsSynchronizing || !Hardware.IsCatalogLoaded || !_context.ParametersLoaded) return false;
        IsSynchronizing = true;
        try
        {
            var changed = false;
            void Apply(StationSourceRole source, SourceRangeRole role, InstrumentRange? current, Action<InstrumentRange?> setter)
            {
                var binding = station.FindSource(source)?.Binding;
                var device = SourceRangeSelections.Device(Hardware, binding);
                var next = SourceRangeSelections.Reconcile(device, binding?.Key ?? "", role, current);
                if (current == next) return;
                setter(next);
                changed = true;
            }
            foreach (var liv in station.LivConditions)
            {
                Apply(StationSourceRole.LdOutput, SourceRangeRole.Current, liv.CurrentRange, r => liv.CurrentRange = r);
                Apply(StationSourceRole.LdOutput, SourceRangeRole.Voltage, liv.VoltageRange, r => liv.VoltageRange = r);
                Apply(SourceRangeSelections.GetLivSourceRole(SourceRangeRole.Power), SourceRangeRole.Power,
                    liv.PowerRange, r => liv.PowerRange = r);
                Apply(SourceRangeSelections.GetLivSourceRole(SourceRangeRole.Backlight), SourceRangeRole.Backlight,
                    liv.BacklightRange, r => liv.BacklightRange = r);
            }
            foreach (var soa in station.SoaConditions)
                Apply(StationSourceRole.SoaOutput, SourceRangeRole.Current, soa.CurrentRange, r => soa.CurrentRange = r);
            foreach (var ea in station.EaConditions)
                Apply(StationSourceRole.EaOutput, SourceRangeRole.Current, ea.CurrentRangeSelection, r => ea.CurrentRangeSelection = r);
            var divergence = station.DivergenceCondition;
            Apply(SourceRangeSelections.GetLivSourceRole(SourceRangeRole.Power), SourceRangeRole.Power,
                divergence.PowerRange, r => divergence.PowerRange = r);
            if (station.IrVrCondition is { } irvr)
            {
                Apply(StationSourceRole.LdOutput, SourceRangeRole.Current, irvr.IrScan.CurrentRange, r => irvr.IrScan.CurrentRange = r);
                Apply(StationSourceRole.LdOutput, SourceRangeRole.Current, irvr.VrScan.CurrentRange, r => irvr.VrScan.CurrentRange = r);
                Apply(StationSourceRole.LdOutput, SourceRangeRole.Voltage, irvr.VrScan.VoltageRange, r => irvr.VrScan.VoltageRange = r);
            }
            return changed;
        }
        finally { IsSynchronizing = false; }
    }
}
