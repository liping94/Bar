using BarChip.View.Services.Devices;
using BarChip.Hardware.Abstractions;
using BarChip.Share.Services;
using System.ComponentModel;
using System.Windows;
using BarChip.View.Conditions;
using Instrument.Models;
using AppContext = BarChip.View.Store.AppContext;
using BarChip.Common.Models.Conditions;
using Prism.Regions;
namespace BarChip.View.ViewModels;

public class TestConditionViewModel : SourceRangeConditionViewModel
{
   private readonly AppContext _context;
   /// <summary>
   /// 初始化 TestConditionViewModel 实例。
   /// </summary>
   /// <param name="context">应用型号与测试参数上下文。</param>
   /// <param name="hardware">硬件访问服务。</param>
   public TestConditionViewModel(AppContext context, HardwareService? hardware = null, INotificationService? notifications = null) : base(context, hardware, notifications)
   {
      _context = context;
      ConditionList = new("LIV", item => item.Duplicate(), item => item.PointCount, LoadCondition, NotifyChanged, Notifications);
      Metering = new(NotifyChanged);
   }

   private LivCondition? _observed;
   public TestConditionListViewModel<LivCondition> ConditionList { get; }
   public MeteringConditionViewModel Metering { get; }
   public bool IsLdPreviewOpen { get; set => SetProperty(ref field, value); }
   public LivCondition? Parameters => _observed;
   public BiasEditorViewModel? EaBias { get; private set => SetProperty(ref field, value); }
   public BiasEditorViewModel? SoaBias { get; private set => SetProperty(ref field, value); }

   protected override StationSourceRole GetSourceRole(SourceRangeRole role) => SourceRangeSelections.GetLivSourceRole(role);
   protected override IReadOnlyList<SourceRangeRole> UsedRoles =>
      [SourceRangeRole.Current, SourceRangeRole.Voltage, SourceRangeRole.Power, SourceRangeRole.Backlight];
   /// <summary>
   /// 获取当前条件引用的档位。
   /// </summary>
   /// <param name="role">档位所属的物理量角色。</param>
   /// <returns>匹配的档位引用；没有可用档位时为 null。</returns>
   protected override InstrumentRange? GetRange(SourceRangeRole role) => role switch
   {
      SourceRangeRole.Current => Parameters?.CurrentRange,
      SourceRangeRole.Voltage => Parameters?.VoltageRange,
      SourceRangeRole.Power => Parameters?.PowerRange,
      SourceRangeRole.Backlight => Parameters?.BacklightRange,
      _ => null
   };
   /// <summary>
   /// 更新当前选择的档位或显示范围。
   /// </summary>
   /// <param name="role">档位所属的物理量角色。</param>
   /// <param name="range">档位或数值范围。</param>
   protected override void SetRange(SourceRangeRole role, InstrumentRange range)
   {
      if (Parameters is not { } p) return;
      switch (role)
      {
         case SourceRangeRole.Current: p.CurrentRange = range; break;
         case SourceRangeRole.Voltage: p.VoltageRange = range; break;
         case SourceRangeRole.Power: p.PowerRange = range; break;
         case SourceRangeRole.Backlight: p.BacklightRange = range; break;
      }
   }

   /// <summary>
   /// 在工位切换后加载该工位的配置。
   /// </summary>
   /// <param name="station">工位。</param>
   protected override void OnStationChanged(StationCondition? station) => ConditionList.Load(station?.LivConditions);

   public override void OnNavigatedFrom(NavigationContext navigationContext)
   {
      Metering.IsAddMenuOpen = false;
      Metering.ClosePointEditor();
   }

   private void LoadCondition(LivCondition? condition)
   {
      if (_observed is not null)
         PropertyChangedEventManager.RemoveHandler(_observed, ParametersChanged, "");
      _observed = condition;
      if (condition is not null)
         PropertyChangedEventManager.AddHandler(condition, ParametersChanged, "");
      EaBias = condition is null ? null : new(condition.EaBias, "SoaEaBias", NotifyChanged);
      SoaBias = condition is null ? null : new(condition.SoaBias, "TestSoaBias", NotifyChanged);
      Metering.Load(condition?.Metering);
      RaisePropertyChanged(nameof(Parameters));
      RefreshSourceRanges();
   }

   private void ParametersChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (e.PropertyName is not (nameof(LivCondition.IsPulse) or nameof(LivCondition.IsContinuous)))
         NotifyChanged();
   }

   private void NotifyChanged()
   {
      if (Station is { } station && !_context.IsSynchronizingSourceRanges)
         _context.NotifyStationConfigurationChanged(station.Id);
   }
}
