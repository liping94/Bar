using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl.Abstractions;

/// <summary>
/// 权限配置的持久化边界。业务层和配置界面不依赖具体数据库 API。
/// </summary>
public interface IPermissionStore : IDisposable
{
   /// <summary>
   /// 成功提交任意配置变更后触发，用于刷新内存权限快照。
   /// </summary>
   event EventHandler? DataChanged;

   /// <summary>
   /// 读取全部模块。
   /// </summary>
   /// <returns>权限模块定义集合。</returns>
   IReadOnlyList<ModuleDefinition> GetModules();

   /// <summary>
   /// 读取全部用户。
   /// </summary>
   /// <returns>用户账号信息集合。</returns>
   IReadOnlyList<UserAccount> GetUsers();

   /// <summary>
   /// 读取全部角色。
   /// </summary>
   /// <returns>角色信息集合。</returns>
   IReadOnlyList<RoleDefinition> GetRoles();

   /// <summary>
   /// 读取指定用户拥有的角色 Id。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <returns>用户已分配的角色标识集合。</returns>
   IReadOnlyList<string> GetUserRoleIds(string userId);

   /// <summary>
   /// 读取指定主体保存的模块权限规则。新权限模型只应为角色配置规则。
   /// </summary>
   /// <param name="subjectType">权限主体类型。</param>
   /// <param name="subjectId">权限主体标识。</param>
   /// <returns>权限判定规则集合。</returns>
   IReadOnlyList<PermissionRule> GetPermissionRules(
      PermissionSubjectType subjectType,
      string subjectId);

   /// <summary>
   /// 读取并验证一份完整权限快照。
   /// </summary>
   /// <returns>权限库的完整数据快照。</returns>
   PermissionDataSet LoadDataSet();

   /// <summary>
   /// 新增或更新模块。
   /// </summary>
   /// <param name="module">权限模块。</param>
   void UpsertModule(ModuleDefinition module);

   /// <summary>
   /// 删除叶子模块，并清理该模块对应的授权规则。
   /// </summary>
   /// <param name="moduleId">权限模块标识。</param>
   void DeleteModule(string moduleId);

   /// <summary>
   /// 新增或更新用户。
   /// </summary>
   /// <param name="user">用户信息。</param>
   void UpsertUser(UserAccount user);

   /// <summary>
   /// 在同一事务中保存账号信息和角色关系。
   /// </summary>
   /// <param name="user">用户信息。</param>
   /// <param name="roleIds">角色信息标识集合。</param>
   void SaveUserWithRoles(UserAccount user, IEnumerable<string> roleIds);

   /// <summary>
   /// 删除用户，并清理其角色和直接授权。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   void DeleteUser(string userId);

   /// <summary>
   /// 新增或更新角色。
   /// </summary>
   /// <param name="role">角色信息。</param>
   void UpsertRole(RoleDefinition role);

   /// <summary>
   /// 在同一事务中保存角色信息和权限规则。
   /// </summary>
   /// <param name="role">角色信息。</param>
   /// <param name="rules">配置规则。</param>
   void SaveRoleWithPermissions(RoleDefinition role, IEnumerable<PermissionRule> rules);

   /// <summary>
   /// 删除角色，并清理用户角色关系和角色授权。
   /// </summary>
   /// <param name="roleId">角色标识。</param>
   void DeleteRole(string roleId);

   /// <summary>
   /// 在一个事务中替换用户的全部角色关系。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <param name="roleIds">角色信息标识集合。</param>
   void ReplaceUserRoles(string userId, IEnumerable<string> roleIds);

   /// <summary>
   /// 替换角色的全部模块权限。
   /// </summary>
   /// <param name="roleId">角色标识。</param>
   /// <param name="rules">配置规则。</param>
   void ReplaceRolePermissions(string roleId, IEnumerable<PermissionRule> rules);
}
