using BarChip.View.Services.Devices;
using BarChip.Hardware.Abstractions;
using BarChip.Share.Services;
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
   public EaConditionViewModel(AppContext context, HardwareService? hardware = null, INotificationService? notifications = null) : base(context, hardware, notifications)
   {
      _context = context;
      ConditionList = new("EA", item => item.Duplicate(), item => item.PointCount, LoadCondition, NotifyChanged, Notifications);
   }

   public TestConditionListViewModel<EaCondition> ConditionList { get; }
   public BiasEditorViewModel? SoaBias { get; private set => SetProperty(ref field, value); }
   private EaCondition? _observed;
   /// <summary>
   /// 配置参数。
   /// </summary>
   public EaCondition? Parameters => _observed;
   public EaPointListViewModel? PointList { get; private set => SetProperty(ref field, value); }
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
   protected override void OnStationChanged(StationCondition? station) => ConditionList.Load(station?.EaConditions);

   private void LoadCondition(EaCondition? condition)
   {
      var station = Station;
      if (_observed is not null)
         PropertyChangedEventManager.RemoveHandler(_observed, ParametersChanged, "");
      _observed = condition;
      SoaBias = condition is null ? null : new(condition.SoaBias, "TestSoaBias", NotifyChanged);
      EaPointListViewModel? pointList = null;
      if (station is not null && _observed is { } parameters)
         pointList = new EaPointListViewModel(parameters, NotifyChanged,
            () => ReferenceEquals(PointList, pointList) && ReferenceEquals(Station, station), Notifications);
      PointList = pointList;
      if (_observed is not null)
         PropertyChangedEventManager.AddHandler(_observed, ParametersChanged, "");
      RaisePropertyChanged(nameof(Parameters));
      RefreshSourceRanges();
   }

   /// <summary>
   /// 在测试参数修改后同步引用并标记草稿。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void ParametersChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (e.PropertyName is not (nameof(EaCondition.IsPulse) or nameof(EaCondition.IsContinuous)))
         NotifyChanged();
   }

   private void NotifyChanged()
   {
      if (Station is { } station && !_context.IsSynchronizingSourceRanges)
         _context.NotifyStationConfigurationChanged(station.Id);
      
   }
}
