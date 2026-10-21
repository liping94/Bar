using System.IO;
using BarChip.View.Conditions;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Constant;

public static class StationNavigation
{
   public const string StationId = "StationId";

   public static NavigationParameters For(Guid id) => new() { { StationId, id } };

   public static StationCondition Resolve(AppContext context, NavigationParameters parameters)
   {
      // 同时支持对象参数和 URI 中的字符串参数。
      if (!Guid.TryParse(parameters[StationId]?.ToString(), out var id) || id == Guid.Empty)
         throw new InvalidDataException("导航缺少有效的工位 ID。");
      var stations = context.Condition?.StationConditions.Where(station => station.Id == id).ToArray();
      if (stations is not { Length: 1 })
         throw new InvalidDataException($"工位 {id} 不存在、已删除或 ID 重复。");
      return stations[0];
   }
}
