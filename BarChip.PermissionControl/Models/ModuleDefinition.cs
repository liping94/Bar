using BarChip.PermissionControl.Enums;

namespace BarChip.PermissionControl.Models;

/// <summary>
/// 描述一项可以授权的模块。模块通过 <see cref="ParentId"/> 组成任意深度的功能树。
/// </summary>
/// <param name="Id">数据库主键。保存后不应更改。</param>
/// <param name="Code">业务代码使用的稳定权限编码，例如 System.Users.Delete。</param>
/// <param name="Name">显示给用户的模块名称。</param>
/// <param name="Type">目录、页面或操作。</param>
/// <param name="ParentId">父模块 Id；根模块为 null。</param>
/// <param name="NavigationTarget">页面对应的 Prism 导航名、View 名或自定义路由。</param>
/// <param name="IconKey">宿主项目资源字典中的图标键。</param>
/// <param name="Description">供管理员理解模块用途的说明。</param>
/// <param name="SortOrder">同级模块排序值，数值越小越靠前。</param>
/// <param name="IsEnabled">停用后，该模块及其全部后代都不能访问。</param>
public sealed record ModuleDefinition(
   string Id,
   string Code,
   string Name,
   ModuleType Type,
   string? ParentId = null,
   string? NavigationTarget = null,
   string? IconKey = null,
   string? Description = null,
   int SortOrder = 0,
   bool IsEnabled = true);
