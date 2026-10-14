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

   /// <summary>读取全部模块。</summary>
   IReadOnlyList<ModuleDefinition> GetModules();

   /// <summary>读取全部用户。</summary>
   IReadOnlyList<UserAccount> GetUsers();

   /// <summary>读取全部角色。</summary>
   IReadOnlyList<RoleDefinition> GetRoles();

   /// <summary>读取指定用户拥有的角色 Id。</summary>
   IReadOnlyList<string> GetUserRoleIds(string userId);

   /// <summary>读取指定主体保存的模块权限规则。新权限模型只应为角色配置规则。</summary>
   IReadOnlyList<PermissionRule> GetPermissionRules(
      PermissionSubjectType subjectType,
      string subjectId);

   /// <summary>读取并验证一份完整权限快照。</summary>
   PermissionDataSet LoadDataSet();

   /// <summary>新增或更新模块。</summary>
   void UpsertModule(ModuleDefinition module);

   /// <summary>删除叶子模块，并清理该模块对应的授权规则。</summary>
   void DeleteModule(string moduleId);

   /// <summary>新增或更新用户。</summary>
   void UpsertUser(UserAccount user);

   /// <summary>删除用户，并清理其角色和直接授权。</summary>
   void DeleteUser(string userId);

   /// <summary>新增或更新角色。</summary>
   void UpsertRole(RoleDefinition role);

   /// <summary>删除角色，并清理用户角色关系和角色授权。</summary>
   void DeleteRole(string roleId);

   /// <summary>在一个事务中替换用户的全部角色关系。</summary>
   void ReplaceUserRoles(string userId, IEnumerable<string> roleIds);

   /// <summary>替换角色的全部模块权限。</summary>
   void ReplaceRolePermissions(string roleId, IEnumerable<PermissionRule> rules);
}
