using BarChip.PermissionControl.Abstractions;
using Prism.Ioc;

namespace BarChip.PermissionControl;

/// <summary>
/// 连接 XAML 无参 ViewModel 与应用依赖注入容器的运行时入口。
/// </summary>
public static class PermissionControlRuntime
{
   private static IPermissionStore? _configuredStore;

   /// <summary>
   /// 为非 Prism 宿主或测试显式提供权限仓储。
   /// </summary>
   /// <param name="store">持久化存储。</param>
   public static void ConfigureStore(IPermissionStore store)
   {
      ArgumentNullException.ThrowIfNull(store);
      Interlocked.Exchange(ref _configuredStore, store);
   }

   /// <summary>
   /// 清除通过 <see cref="ConfigureStore" /> 设置的仓储，让后续 ViewModel 回到 Prism 解析。
   /// </summary>
   public static void ClearConfiguredStore()
   {
      Interlocked.Exchange(ref _configuredStore, null);
   }

   /// <summary>
   /// 解析持久化存储。
   /// </summary>
   /// <returns>已配置的权限持久化服务。</returns>
   internal static IPermissionStore ResolveStore()
   {
      var configuredStore = Volatile.Read(ref _configuredStore);
      if (configuredStore is not null)
         return configuredStore;

      try
      {
         return ContainerLocator.Container.Resolve<IPermissionStore>();
      }
      catch (Exception exception)
      {
         throw new InvalidOperationException(
            "IPermissionStore is not configured. Register it in Prism or call PermissionControlRuntime.ConfigureStore before opening the view.",
            exception);
      }
   }
}
