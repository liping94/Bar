using BarChip.PermissionControl;
using Prism.Ioc;
using Prism.Regions;

namespace BarChip.View.Services.Navigation;

/// <summary>
/// 在创建或复用导航页面前检查权限，包括历史导航。
/// </summary>
public sealed class PermissionNavigationLoader : IRegionNavigationContentLoader
{
   private readonly RegionNavigationContentLoader _inner;
   /// <summary>
   /// 初始化 PermissionNavigationLoader 实例。
   /// </summary>
   /// <param name="container">服务容器。</param>
   public PermissionNavigationLoader(IContainerExtension container) => _inner = new RegionNavigationContentLoader(container);
   /// <summary>
   /// 校验导航权限后加载目标页面。
   /// </summary>
   /// <param name="region">目标导航区域。</param>
   /// <param name="context">执行上下文。</param>
   /// <returns>已通过权限检查的导航页面内容。</returns>
   public object LoadContent(IRegion region, NavigationContext context)
   {
      var target = Uri.UnescapeDataString(context.Uri.OriginalString.Split('?')[0].TrimStart('/'));
      if (!PermissionSession.Current.CanNavigate(target)) throw new UnauthorizedAccessException(Language.LangService.Instance.GetValue("UiYourAccountCannotOpenThisPage"));
      return _inner.LoadContent(region, context);
   }
}
