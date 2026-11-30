using System.IO;
using BarChip.View.Conditions;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Constant;

public static class StationNavigation
{
   public const string StationId = "StationId";
   private const string ConfigurationEntry = "StationConfigurationEntry";

   /// <summary>
   /// 获取指定对象对应的配置。
   /// </summary>
   /// <param name="id">稳定标识。</param>
   /// <returns>包含稳定工位标识的导航参数。</returns>
   public static NavigationParameters For(Guid id, bool fromConfiguration = false)
   {
      var parameters = new NavigationParameters { { StationId, id } };
      if (fromConfiguration) parameters.Add(ConfigurationEntry, true);
      return parameters;
   }

   internal static bool IsConfigurationEntry(NavigationParameters parameters) =>
      parameters.TryGetValue<bool>(ConfigurationEntry, out var enabled) && enabled;

   /// <summary>
   /// 解析指定键对应的对象或路径。
   /// </summary>
   /// <param name="context">应用型号与测试参数上下文。</param>
   /// <param name="parameters">配置参数。</param>
   /// <returns>指定工位的测试条件。</returns>
   public static StationCondition Resolve(AppContext context, NavigationParameters parameters)
   {
      // 同时支持对象参数和 URI 中的字符串参数。
      if (!Guid.TryParse(parameters[StationId]?.ToString(), out var id) || id == Guid.Empty)
         throw new InvalidDataException(Language.LangService.Instance.GetValue("UiNavigationRequiresAValidStationID"));
      var stations = context.Condition?.StationConditions.Where(station => station.Id == id).ToArray();
      if (stations is not { Length: 1 })
         throw new InvalidDataException(Language.LangService.Instance.Format("UiStation0IsMissingDeletedOrHasADuplicate", id));
      if (!IsConfigurationEntry(parameters) && !context.IsStationEnabled(stations[0]))
         throw new InvalidDataException(Language.LangService.Instance.GetValue("UiStationNotEnabled"));
      return stations[0];
   }
}
