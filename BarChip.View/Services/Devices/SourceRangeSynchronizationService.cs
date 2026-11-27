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
            var bindings = station.Info?.DeviceBindings.Where(b => b.Kind == StationDeviceKinds.SourceMeter).ToArray()
                ?? Array.Empty<StationDeviceBinding>();
            // 多源表沿用条件的 Key；单源表允许跟随工位中对 Key 的重命名。
            string Key(string key) => bindings.Any(b => b.Key == key) || bindings.Length != 1 ? key : bindings[0].Key;
            void Apply(InstrumentRange? current, InstrumentRange? next, Action<InstrumentRange?> setter)
            {
                if (current == next) return;
                setter(next);
                changed = true;
            }
            if (station.LivCondition is { } liv)
            {
                var key = Key(liv.SourceDeviceKey);
                var device = SourceRangeSelections.Device(Hardware, station, key);
                if (liv.SourceDeviceKey != key) { liv.SourceDeviceKey = key; changed = true; }
                Apply(liv.CurrentRange, SourceRangeSelections.Reconcile(device,key,SourceRangeRole.Current,liv.CurrentRange), r => liv.CurrentRange = r);
                Apply(liv.VoltageRange, SourceRangeSelections.Reconcile(device,key,SourceRangeRole.Voltage,liv.VoltageRange), r => liv.VoltageRange = r);
                Apply(liv.PowerRange, SourceRangeSelections.Reconcile(device,key,SourceRangeRole.Power,liv.PowerRange), r => liv.PowerRange = r);
                Apply(liv.BacklightRange, SourceRangeSelections.Reconcile(device,key,SourceRangeRole.Backlight,liv.BacklightRange), r => liv.BacklightRange = r);
            }
            if (station.SoaCondition is { } soa)
            {
                var key = Key(station.LivCondition?.SourceDeviceKey ?? "smu1");
                var device = SourceRangeSelections.Device(Hardware, station, key);
                Apply(soa.CurrentRange, SourceRangeSelections.Reconcile(device, key, SourceRangeRole.Current, soa.CurrentRange),
                    range => soa.CurrentRange = range);
            }
            if (station.EaCondition is { } ea)
            {
                var key = Key(ea.SourceDeviceKey);
                var device = SourceRangeSelections.Device(Hardware, station, key);
                if (ea.SourceDeviceKey != key) { ea.SourceDeviceKey = key; changed = true; }
                Apply(ea.CurrentRangeSelection, SourceRangeSelections.Reconcile(device,key,SourceRangeRole.Current,ea.CurrentRangeSelection), r => ea.CurrentRangeSelection = r);
                Apply(ea.FrontRangeSelection, SourceRangeSelections.Reconcile(device,key,SourceRangeRole.Power,ea.FrontRangeSelection), r => ea.FrontRangeSelection = r);
                Apply(ea.BackRangeSelection, SourceRangeSelections.Reconcile(device,key,SourceRangeRole.Backlight,ea.BackRangeSelection), r => ea.BackRangeSelection = r);
            }
            if (station.IrVrCondition is { } irvr)
            {
                var key = Key(irvr.SourceDeviceKey);
                var device = SourceRangeSelections.Device(Hardware, station, key);
                if (irvr.SourceDeviceKey != key) { irvr.SourceDeviceKey = key; changed = true; }
                Apply(irvr.IrScan.CurrentRange, SourceRangeSelections.Reconcile(device, key, SourceRangeRole.Current, irvr.IrScan.CurrentRange),
                    range => irvr.IrScan.CurrentRange = range);
                Apply(irvr.VrScan.CurrentRange, SourceRangeSelections.Reconcile(device, key, SourceRangeRole.Current, irvr.VrScan.CurrentRange),
                    range => irvr.VrScan.CurrentRange = range);
                Apply(irvr.VrScan.VoltageRange, SourceRangeSelections.Reconcile(device, key, SourceRangeRole.Voltage, irvr.VrScan.VoltageRange),
                    range => irvr.VrScan.VoltageRange = range);
            }
            return changed;
        }
        finally { IsSynchronizing = false; }
    }
}
