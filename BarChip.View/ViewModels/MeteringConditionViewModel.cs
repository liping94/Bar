using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Models;
using BarChip.View.Uc.UcMetering.ViewModels;
using HandyControl.Controls;
using System.Collections.ObjectModel;
using System.IO;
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
         new IthMeteringViewModel(GetOrCreateCondition(condition, CtrlType.Ith, "Ith计算")),
        new RsMeteringViewModel(GetOrCreateCondition(condition, CtrlType.Rs, "Rs计算")),
         new IoMeteringViewModel(GetOrCreateCondition(condition, CtrlType.Iop, "Iop")),
         new IoMeteringViewModel(GetOrCreateCondition(condition, CtrlType.PoBpo, "Pobpo")),

      ]);
   }

   private static ConditionItem GetOrCreateCondition(Condition condition, CtrlType type, string title)
   {
      var matches = condition.Items!.Where(item => item.AddInfo?.Type == type).ToArray();
      if (matches.Length > 1)
         throw new InvalidDataException($"当前工位存在多份 {type} 卡片配置，无法确定对应参数。");
      if (matches.Length == 1)
         return matches[0];

      var item = new ConditionItem
      {
         Title = title,
         AddInfo = new UcAddInfo { Type = type, Title = title }
      };
      condition.Items.Add(item);
      return item;
   }
}
