using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Uc.UcMetering.ViewModels;
using System.Collections.ObjectModel;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

/// <summary>计量点条件；卡片布局由代码决定，参数属于当前工位。</summary>
public class MeteringConditionViewModel(AppContext context) : StationPageViewModel(context)
{
   public ObservableCollection<CalcBaseViewModel> Cards { get; } = [];

   protected override void OnStationChanged(StationCondition? station)
   {
      Cards.Clear();
      if (station is null)
         return;
      var condition = station.MeteringCondition ??= new Condition();
      condition.Items ??= [];
      Cards?.AddRange([
         new IthMeteringViewModel(condition.GetOrCreateCondition(DataType.Ith,"Ith计算")),
        new RsMeteringViewModel(condition.GetOrCreateCondition(DataType.Rs,"Rs计算")),
         new IoMeteringViewModel(condition.GetOrCreateCondition(DataType.Iop,"Iop")),
         new IoMeteringViewModel(condition.GetOrCreateCondition(DataType.PoBpo,"PoBpo"))
      ]);
   }


}
