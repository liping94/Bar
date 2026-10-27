using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl.Abstractions;

/// <summary>
/// 权限查询入口。调用方应始终使用功能 Code，不要依赖显示名称。
/// </summary>
public interface IPermissionService : IDisposable
{
   /// <summary>
   /// 返回完整判定结果，适合业务保护、审计和问题排查。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <param name="moduleCode">权限模块编码。</param>
   /// <returns>包含允许状态和原因的权限判定结果。</returns>
   AuthorizationResult Authorize(string userId, string moduleCode);

   /// <summary>
   /// 判断用户是否拥有指定模块编码的权限。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <param name="moduleCode">权限模块编码。</param>
   /// <returns>用户是否拥有指定模块编码的权限的判断结果。</returns>
   bool HasPermission(string userId, string moduleCode);

   /// <summary>
   /// 获取用户实际可以访问的全部模块，不包含仅用于组织树的父级容器。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <returns>权限模块定义集合。</returns>
   IReadOnlyList<ModuleDefinition> GetAuthorizedModules(string userId);

   /// <summary>
   /// 获取用于菜单展示的模块树，并自动保留授权节点所需的父级容器。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <returns>包含实际权限的模块树节点集合。</returns>
   IReadOnlyList<ModuleAccessNode> GetVisibleModuleTree(string userId);
}
