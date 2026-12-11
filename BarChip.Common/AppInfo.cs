using System.Globalization;
using System.Reflection;

namespace BarChip.Common;

public class AppInfo
{
   private static readonly Lazy<AppInfo> Lazy = new(() => new AppInfo());
   /// <summary>
   /// 共享实例。
   /// </summary>
   public static AppInfo Instance => Lazy.Value;

   /// <summary>
   /// 软件发布者。
   /// </summary>
   public string Publisher => "";
   /// <summary>
   /// 版权信息。
   /// </summary>
   public string CopyRight => "CopyRight© 武汉普赛斯电子技术有限公司";
   /// <summary>
   /// 数据或组件版本。
   /// </summary>
   public Version? Version => Assembly.GetEntryAssembly()?.GetName().Version;
   /// <summary>
   /// 应用程序集记录的构建时间，按当前机器的时区显示。
   /// </summary>
   public DateTime? BuildTime { get; } = ReadBuildTime();
   /// <summary>
   /// 应用名称。
   /// </summary>
   public string AppName => "PSS Bar Test";

   private static DateTime? ReadBuildTime()
   {
      var value = Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>()
         .FirstOrDefault(attribute => attribute.Key == "BuildTimeUtc")?.Value;

      return DateTime.TryParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var buildTime)
         ? buildTime.ToLocalTime()
         : null;
   }
}
