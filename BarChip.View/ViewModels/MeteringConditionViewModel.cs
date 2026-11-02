using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Uc.UcMetering.ViewModels;
using System.Collections.ObjectModel;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>
/// 计量点条件；卡片布局由代码决定，参数属于当前工位。
/// </summary>
/// <param name="context">应用型号与测试参数上下文。</param>
public class MeteringConditionViewModel(AppContext context) : StationPageViewModel(context)
{
   /// <summary>
   /// 计量参数卡片集合。
   /// </summary>
   public ObservableCollection<CalcBaseViewModel> Cards { get; } = [];

   /// <summary>
   /// 在工位切换后加载该工位的配置。
   /// </summary>
   /// <param name="station">工位。</param>
   protected override void OnStationChanged(StationCondition? station)
   {
      Cards.Clear();
      if (station is null)
         return;
      var condition = station.MeteringCondition ??= new Condition();
      var vfCondition = station.VoltageCondition ??= new VoltageCondition();
      condition.Items ??= [];
      Cards?.AddRange([
         new IthMeteringViewModel(condition.GetOrCreateCondition(DataType.Ith,Language.LangService.Instance.GetValue("UiIthCalculation"))),
         new RsMeteringViewModel(condition.GetOrCreateCondition(DataType.Rs,Language.LangService.Instance.GetValue("UiRsCalculation"))),
         new RsMeteringViewModel(condition.GetOrCreateCondition(DataType.Se,Language.LangService.Instance.GetValue("UiSECalculation"))),
         new RsMeteringViewModel(condition.GetOrCreateCondition(DataType.PoKink,Language.LangService.Instance.GetValue("UiFrontPowerKinkCalculation"))),
         new RsMeteringViewModel(condition.GetOrCreateCondition(DataType.BpoKink, Language.LangService.Instance.GetValue("UiBackPowerKinkCalculation"))),
         new IoMeteringViewModel(condition.GetOrCreateCondition(DataType.Io,Language.LangService.Instance.GetValue("UiIoCurrentCalculation"))),
         new IoMeteringViewModel(condition.GetOrCreateCondition(DataType.Po,Language.LangService.Instance.GetValue("UiFrontPowerCalculation"))),
         new BackPowerViewModel(condition.GetOrCreateCondition(DataType.Bpo,Language.LangService.Instance.GetValue("UiBackPowerCalculation"))),
         new VoltageMeteringViewModel (vfCondition),
      ]);
   }


}
