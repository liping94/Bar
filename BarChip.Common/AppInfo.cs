using System.Reflection;

namespace BarChip.Common;

public class AppInfo
{
   private static readonly Lazy<AppInfo> Lazy = new(() => new AppInfo());
   public static AppInfo Instance => Lazy.Value;

   public string Publisher =>"";
   public string CopyRight => "CopyRight© 武汉普赛斯电子技术有限公司";
   public Version? Version => Assembly.GetEntryAssembly()?.GetName().Version;
   public string AppName => "PSS BAR";
}