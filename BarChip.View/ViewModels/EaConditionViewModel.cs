using BarChip.View.Services.Devices;
using BarChip.Hardware.Abstractions;
using System.ComponentModel;
using System.Windows;
using BarChip.View.Conditions;
using Instrument.Models;
using AppContext = BarChip.View.Store.AppContext;
using BarChip.Common.Models.Conditions;

namespace BarChip.View.ViewModels;

public class EaConditionViewModel : SourceRangeConditionViewModel
{
   private readonly AppContext _context;
   /// <summary>
   /// 初始化 EaConditionViewModel 实例。
   /// </summary>
   /// <param name="context">应用型号与测试参数上下文。</param>
   /// <param name="hardware">硬件访问服务。</param>
   public EaConditionViewModel(AppContext context, HardwareService? hardware = null) : base(context, hardware) => _context = context;
   private EaCondition? _observed;
   /// <summary>
   /// 配置参数。
   /// </summary>
   public EaCondition? Parameters => Station?.EaCondition;
   public EaPointListViewModel? PointList { get; private set => SetProperty(ref field, value); }
   /// <summary>
   /// 是否具有工位。
   /// </summary>
   public bool HasStation => Station is not null;
   protected override StationSourceRole GetSourceRole(SourceRangeRole role) => StationSourceRole.EaOutput;
   protected override IReadOnlyList<SourceRangeRole> UsedRoles => [SourceRangeRole.Current];
   /// <summary>
   /// 获取当前条件引用的档位。
   /// </summary>
   /// <param name="role">档位所属的物理量角色。</param>
   /// <returns>匹配的档位引用；没有可用档位时为 null。</returns>
   protected override InstrumentRange? GetRange(SourceRangeRole role) =>
      role == SourceRangeRole.Current ? Parameters?.CurrentRangeSelection : null;
   /// <summary>
   /// 更新当前选择的档位或显示范围。
   /// </summary>
   /// <param name="role">档位所属的物理量角色。</param>
   /// <param name="range">档位或数值范围。</param>
   protected override void SetRange(SourceRangeRole role, InstrumentRange range)
   {
      if (role == SourceRangeRole.Current && Parameters is { } parameters) parameters.CurrentRangeSelection = range;
   }

   /// <summary>
   /// 在工位切换后加载该工位的配置。
   /// </summary>
   /// <param name="station">工位。</param>
   protected override void OnStationChanged(StationCondition? station)
   {
      if (_observed is not null)
         PropertyChangedEventManager.RemoveHandler(_observed, ParametersChanged, "");
      if (station is not null) station.EaCondition ??= new EaCondition();
      _observed = station?.EaCondition;
      EaPointListViewModel? pointList = null;
      if (station is not null && _observed is { } parameters)
         pointList = new EaPointListViewModel(parameters, () => _context.NotifyStationConfigurationChanged(station.Id),
            () => ReferenceEquals(PointList, pointList) && ReferenceEquals(Station, station));
      PointList = pointList;
      if (_observed is not null)
         PropertyChangedEventManager.AddHandler(_observed, ParametersChanged, "");
      RaisePropertyChanged(nameof(Parameters));
      RaisePropertyChanged(nameof(HasStation));
      RefreshSourceRanges();
   }

   /// <summary>
   /// 在测试参数修改后同步引用并标记草稿。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void ParametersChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (_context.IsSynchronizingSourceRanges) return;
      if (Station is { } station && e.PropertyName is not (nameof(EaCondition.IsPulse) or nameof(EaCondition.IsContinuous)))
         _context.NotifyStationConfigurationChanged(station.Id);
   }
}
