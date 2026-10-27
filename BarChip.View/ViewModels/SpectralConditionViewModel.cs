using BarChip.View.Conditions;
using BarChip.View.Uc.UcMetering.ViewModels;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 初始化 SpectralConditionViewModel 实例。
/// </summary>
/// <param name="context">应用型号与测试参数上下文。</param>
public class SpectralConditionViewModel(AppContext context) : StationPageViewModel(context)
{
   /// <summary>
   /// 光谱计量配置。
   /// </summary>
   public SpectralMeteringViewModel? SpectralMetering
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>
   /// 在工位切换后加载该工位的配置。
   /// </summary>
   /// <param name="station">工位。</param>
   protected override void OnStationChanged(StationCondition? station)
   {
      if (station is null)
      {
         SpectralMetering = null;
         return;
      }

      var condition = station.SpectralCondition ??= new SpectralCondition();
      SpectralMetering = new SpectralMeteringViewModel(condition);
   }
}
