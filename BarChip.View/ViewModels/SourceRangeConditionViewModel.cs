using BarChip.View.Services.Devices;
using System.Windows;
using BarChip.Share.Services;
using BarChip.View.Conditions;
using Instrument.Models;
using BarChip.Hardware.Abstractions;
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
    protected readonly INotificationService Notifications;
    protected bool RefreshingRanges;
    private readonly Dictionary<SourceRangeRole,IReadOnlyList<InstrumentRange>> _choices = new();
    /// <summary>
    /// 初始化 SourceRangeConditionViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    /// <param name="hardware">硬件访问服务。</param>
    /// <param name="notifications">消息提示服务。</param>
    protected SourceRangeConditionViewModel(AppContext context,HardwareService? hardware,INotificationService? notifications=null) : base(context)
    {
        Context=context; Hardware=hardware; Notifications=notifications ?? GrowlNotificationService.Default;
        if (hardware is not null) context.BindHardware(hardware);
        if (hardware is not null) WeakEventManager<HardwareService,EventArgs>.AddHandler(hardware,nameof(hardware.CatalogChanged),(_,_)=>RefreshSourceRanges());
        WeakEventManager<AppContext,Store.StationConfigurationChangedEventArgs>.AddHandler(context,nameof(context.StationConfigurationChanged),(_,e)=>
        { if (Station?.Id==e.StationId) RefreshSourceRanges(); });
    }
    /// <summary>
    /// 工位设置中为指定档位分配源表的用途。
    /// </summary>
    protected abstract StationSourceRole GetSourceRole(SourceRangeRole role);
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
    protected abstract IReadOnlyList<SourceRangeRole> UsedRoles { get; }
    /// <summary>
    /// 当前范围集合。
    /// </summary>
    public IReadOnlyList<InstrumentRange> CurrentRanges => Choices(SourceRangeRole.Current);
    /// <summary>
    /// 可选电压档位。
    /// </summary>
    public IReadOnlyList<InstrumentRange> VoltageRanges => Choices(SourceRangeRole.Voltage);
    /// <summary>
    /// 可选的功率探测电流档位。
    /// </summary>
    public IReadOnlyList<InstrumentRange> PowerRanges => Choices(SourceRangeRole.Power);
    /// <summary>
    /// 可选的背光探测电流档位。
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
        var binding = Station?.FindSource(GetSourceRole(role))?.Binding;
        if (binding is null) return;
        var device = SourceRangeSelections.Device(Hardware, binding);
        if (SourceRangeSelections.Validate(device, binding.Key, role, value).Length > 0) return;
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
    /// 当前选中的功率探测电流档位。
    /// </summary>
    public InstrumentRange? SelectedPowerRange
    {
        get => Selected(SourceRangeRole.Power);
        set => Select(SourceRangeRole.Power, value);
    }
    /// <summary>
    /// 当前选中的背光探测电流档位。
    /// </summary>
    public InstrumentRange? SelectedBacklightRange
    {
        get => Selected(SourceRangeRole.Backlight);
        set => Select(SourceRangeRole.Backlight, value);
    }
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
            foreach (var role in UsedRoles)
            {
                var binding = Station?.FindSource(GetSourceRole(role))?.Binding;
                var device = SourceRangeSelections.Device(Hardware, binding);
                _choices[role] = SourceRangeSelections.Choices(device, binding?.Key ?? "", role);
            }
            RaisePropertyChanged(nameof(CurrentRanges));
            RaisePropertyChanged(nameof(VoltageRanges));
            RaisePropertyChanged(nameof(PowerRanges));
            RaisePropertyChanged(nameof(BacklightRanges));
            RaisePropertyChanged(nameof(SelectedCurrentRange));
            RaisePropertyChanged(nameof(SelectedVoltageRange));
            RaisePropertyChanged(nameof(SelectedPowerRange));
            RaisePropertyChanged(nameof(SelectedBacklightRange));
        }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or OverflowException)
        { Notifications.Error(Language.LangService.Instance.Format("UiCannotParseRangeSettings0", e.Message)); }
        finally { RefreshingRanges=false; }
    }
}
