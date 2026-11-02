using BarChip.View.Services.Devices;
using System.ComponentModel;
using System.Windows;
using BarChip.View.Conditions;
using Instrument.Models;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public class TestConditionViewModel : SourceRangeConditionViewModel
{
   private readonly AppContext _context;
   /// <summary>
   /// 初始化 TestConditionViewModel 实例。
   /// </summary>
   /// <param name="context">应用型号与测试参数上下文。</param>
   /// <param name="hardware">硬件访问服务。</param>
   public TestConditionViewModel(AppContext context, HardwareService? hardware = null) : base(context, hardware) => _context = context;
   private LivCondition? _observed;
   /// <summary>
   /// 配置参数。
   /// </summary>
   public LivCondition? Parameters => Station?.LivCondition;

   /// <summary>
   /// 所选源表在工位绑定中的键。
   /// </summary>
   public override string SourceDeviceKey
   {
      get => Parameters?.SourceDeviceKey ?? "smu1";
      set { if (Parameters is not null && !string.IsNullOrWhiteSpace(value) && value != Parameters.SourceDeviceKey) { Parameters.SourceDeviceKey = value; RefreshSourceRanges(); } }
   }
   /// <summary>
   /// 获取当前条件引用的档位。
   /// </summary>
   /// <param name="role">档位所属的物理量角色。</param>
   /// <returns>匹配的档位引用；没有可用档位时为 null。</returns>
   protected override InstrumentRange? GetRange(SourceRangeRole role) => role switch
   {
      SourceRangeRole.Current => Parameters?.CurrentRange, SourceRangeRole.Voltage => Parameters?.VoltageRange,
      SourceRangeRole.Power => Parameters?.PowerRange, _ => Parameters?.BacklightRange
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
   protected override void OnStationChanged(StationCondition? station)
   {
      if (_observed is not null)
         PropertyChangedEventManager.RemoveHandler(_observed, ParametersChanged, "");
      if (station is not null) station.LivCondition ??= new LivCondition();
      _observed = station?.LivCondition;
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
      if (_context.IsSynchronizingSourceRanges) return;
      if (Station is { } station && e.PropertyName is not (nameof(LivCondition.IsPulse) or nameof(LivCondition.IsContinuous)))
         _context.NotifyStationConfigurationChanged(station.Id);
   }
}
