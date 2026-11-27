using BarChip.View.Services.Devices;
using System.Windows;
using BarChip.View.Conditions;
using HandyControl.Controls;
using HandyControl.Data;
using Instrument.Models;
using AppContext = BarChip.View.Store.AppContext;
using BarChip.Common.Models.Conditions;

namespace BarChip.View.ViewModels;

/// <summary>
/// LIV/EA 从工位当前绑定的源表读取有效档位。
/// </summary>
public abstract class SourceRangeConditionViewModel : StationPageViewModel
{
    protected readonly AppContext Context;
    protected readonly HardwareService? Hardware;
    protected bool RefreshingRanges;
    private readonly Dictionary<SourceRangeRole,IReadOnlyList<InstrumentRange>> _choices = new();
    /// <summary>
    /// 初始化 SourceRangeConditionViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    /// <param name="hardware">硬件访问服务。</param>
    protected SourceRangeConditionViewModel(AppContext context,HardwareService? hardware) : base(context)
    {
        Context=context; Hardware=hardware;
        if (hardware is not null) context.BindHardware(hardware);
        if (hardware is not null) WeakEventManager<HardwareService,EventArgs>.AddHandler(hardware,nameof(hardware.CatalogChanged),(_,_)=>RefreshSourceRanges());
        WeakEventManager<AppContext,Store.StationConfigurationChangedEventArgs>.AddHandler(context,nameof(context.StationConfigurationChanged),(_,e)=>
        { if (Station?.Id==e.StationId) RefreshSourceRanges(); });
    }
    /// <summary>
    /// 所选源表在工位绑定中的键。
    /// </summary>
    public abstract string SourceDeviceKey { get; set; }
    /// <summary>
    /// 获取当前条件引用的档位。
    /// </summary>
    /// <param name="role">档位所属的物理量角色。</param>
    /// <returns>匹配的档位引用；没有可用档位时为 null。</returns>
    protected abstract InstrumentRange? GetRange(SourceRangeRole role);
    /// <summary>
    /// 更新当前选择的档位或显示范围。
    /// </summary>
    /// <param name="role">档位所属的物理量角色。</param>
    /// <param name="range">档位或数值范围。</param>
    protected abstract void SetRange(SourceRangeRole role,InstrumentRange range);
    /// <summary>
    /// 已使用的设备角色。
    /// </summary>
    protected virtual IReadOnlyList<SourceRangeRole> UsedRoles => SourceRangeRoles.All.Select(r=>r.Role).ToArray();
    /// <summary>
    /// 当前范围集合。
    /// </summary>
    public IReadOnlyList<InstrumentRange> CurrentRanges => Choices(SourceRangeRole.Current);
    /// <summary>
    /// 可选电压档位。
    /// </summary>
    public IReadOnlyList<InstrumentRange> VoltageRanges => Choices(SourceRangeRole.Voltage);
    /// <summary>
    /// 可选光功率档位。
    /// </summary>
    public IReadOnlyList<InstrumentRange> PowerRanges => Choices(SourceRangeRole.Power);
    /// <summary>
    /// 可用背光量程。
    /// </summary>
    public IReadOnlyList<InstrumentRange> BacklightRanges => Choices(SourceRangeRole.Backlight);
    /// <summary>
    /// 生成当前条件可选的档位列表。
    /// </summary>
    /// <param name="role">档位所属的物理量角色。</param>
    /// <returns>界面可选择的源表档位引用集合。</returns>
    private IReadOnlyList<InstrumentRange> Choices(SourceRangeRole role) => _choices.TryGetValue(role,out var result)?result:Array.Empty<InstrumentRange>();
    /// <summary>
    /// 查找与当前保存引用对应的选项。
    /// </summary>
    /// <param name="role">档位所属的物理量角色。</param>
    /// <returns>匹配的档位引用；没有可用档位时为 null。</returns>
    protected InstrumentRange? Selected(SourceRangeRole role)
    {
        var current=GetRange(role);return current is null?null:Choices(role).FirstOrDefault(c=>SourceRangeSelections.Matches(current,c));
    }
    /// <summary>
    /// 更新当前选择。
    /// </summary>
    /// <param name="role">档位所属的物理量角色。</param>
    /// <param name="value">待处理的值。</param>
    protected void Select(SourceRangeRole role,InstrumentRange? value)
    {
        if (RefreshingRanges || value is null || value==GetRange(role)) return;
        var device=SourceRangeSelections.Device(Hardware,Station,SourceDeviceKey);
        if (SourceRangeSelections.Validate(device,SourceDeviceKey,role,value).Length>0) return;
        SetRange(role,value);
        if(Station is not null)Context.NotifyStationConfigurationChanged(Station.Id);
    }
    /// <summary>
    /// 当前选中的电流档位。
    /// </summary>
    public InstrumentRange? SelectedCurrentRange { get=>Selected(SourceRangeRole.Current); set=>Select(SourceRangeRole.Current,value); }
    /// <summary>
    /// 当前选中的电压档位。
    /// </summary>
    public InstrumentRange? SelectedVoltageRange { get=>Selected(SourceRangeRole.Voltage); set=>Select(SourceRangeRole.Voltage,value); }
    /// <summary>
    /// 当前选中的光功率档位。
    /// </summary>
    public InstrumentRange? SelectedPowerRange { get=>Selected(SourceRangeRole.Power); set=>Select(SourceRangeRole.Power,value); }
    /// <summary>
    /// 当前选中的背光档位。
    /// </summary>
    public InstrumentRange? SelectedBacklightRange { get=>Selected(SourceRangeRole.Backlight); set=>Select(SourceRangeRole.Backlight,value); }
    /// <summary>
    /// 刷新源表档位引用。
    /// </summary>
    protected void RefreshSourceRanges()
    {
        if (RefreshingRanges || Context.IsSynchronizingSourceRanges) return;
        RefreshingRanges=true;
        try
        {
            if (Context.SynchronizeSourceRanges(Station) && Station is { } station)
                Context.NotifyStationConfigurationChanged(station.Id);
            var device=SourceRangeSelections.Device(Hardware,Station,SourceDeviceKey);
            foreach(var role in UsedRoles) _choices[role]=SourceRangeSelections.Choices(device,SourceDeviceKey,role);
            foreach(var property in new[]{nameof(CurrentRanges),nameof(VoltageRanges),nameof(PowerRanges),nameof(BacklightRanges),nameof(SelectedCurrentRange),nameof(SelectedVoltageRange),nameof(SelectedPowerRange),nameof(SelectedBacklightRange)}) RaisePropertyChanged(property);
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or OverflowException)
        { Growl.Error(new GrowlInfo { Message=Language.LangService.Instance.Format("UiCannotParseRangeSettings0", e.Message),Token="HomePage",WaitTime=5 }); }
        finally { RefreshingRanges=false; }
    }
}
