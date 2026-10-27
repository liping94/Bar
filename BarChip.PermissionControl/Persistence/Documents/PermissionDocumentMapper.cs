using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>
/// 集中维护领域模型和数据库文档之间的映射，避免映射代码散落在仓储方法中。
/// </summary>
internal static class PermissionDocumentMapper
{
   /// <summary>
   /// 将持久化文档转换为领域模型。
   /// </summary>
   /// <param name="document">持久化文档对象。</param>
   /// <returns>权限模块定义。</returns>
   internal static ModuleDefinition ToModel(this ModuleDocument document) => new(
      document.Id,
      document.Code,
      document.Name,
      document.Type,
      document.ParentId,
      document.NavigationTarget,
      document.IconKey,
      document.Description,
      document.SortOrder,
      document.IsEnabled);

   /// <summary>
   /// 将领域模型转换为持久化文档。
   /// </summary>
   /// <param name="module">权限模块。</param>
   /// <returns>用于存储的权限模块文档。</returns>
   internal static ModuleDocument ToDocument(this ModuleDefinition module) => new()
   {
      Id = module.Id.Trim(),
      Code = module.Code.Trim(),
      Name = module.Name.Trim(),
      Type = module.Type,
      ParentId = NullIfWhiteSpace(module.ParentId),
      NavigationTarget = NullIfWhiteSpace(module.NavigationTarget),
      IconKey = NullIfWhiteSpace(module.IconKey),
      Description = NullIfWhiteSpace(module.Description),
      SortOrder = module.SortOrder,
      IsEnabled = module.IsEnabled
   };

   /// <summary>
   /// 将持久化文档转换为领域模型。
   /// </summary>
   /// <param name="document">持久化文档对象。</param>
   /// <returns>用户账号信息。</returns>
   internal static UserAccount ToModel(this UserDocument document) => new UserAccount
   {
      Id = document.Id,
      UserName = document.UserName,
      DisplayName = document.DisplayName,
      IsEnabled = document.IsEnabled,
      IsSuperAdministrator = document.IsSuperAdministrator,
      Credential = !string.IsNullOrWhiteSpace(document.PasswordHash) &&
                                                                         !string.IsNullOrWhiteSpace(document.PasswordSalt)
         ? new PasswordCredential(document.PasswordHash, document.PasswordSalt)
         : null
   };
   /// <summary>
   /// 将领域模型转换为持久化文档。
   /// </summary>
   /// <param name="user">用户信息。</param>
   /// <returns>用于存储的用户文档。</returns>
   internal static UserDocument ToDocument(this UserAccount user) => new()
   {
      Id = user.Id.Trim(),
      UserName = user.UserName.Trim(),
      DisplayName = NullIfWhiteSpace(user.DisplayName),
      IsEnabled = user.IsEnabled!.Value,
      IsSuperAdministrator = user.IsSuperAdministrator,
      PasswordHash = user.Credential?.Hash,
      PasswordSalt = user.Credential?.Salt
   };

   /// <summary>
   /// 将持久化文档转换为领域模型。
   /// </summary>
   /// <param name="document">持久化文档对象。</param>
   /// <returns>角色信息。</returns>
   internal static RoleDefinition ToModel(this RoleDocument document) => new(
      document.Id,
      document.Name,
      document.Description,
      document.IsEnabled);

   /// <summary>
   /// 将领域模型转换为持久化文档。
   /// </summary>
   /// <param name="role">角色信息。</param>
   /// <returns>用于存储的角色文档。</returns>
   internal static RoleDocument ToDocument(this RoleDefinition role) => new()
   {
      Id = role.Id.Trim(),
      Name = role.Name.Trim(),
      Description = NullIfWhiteSpace(role.Description),
      IsEnabled = role.IsEnabled
   };

   /// <summary>
   /// 将持久化文档转换为领域模型。
   /// </summary>
   /// <param name="document">持久化文档对象。</param>
   /// <returns>用户与角色的关联信息。</returns>
   internal static UserRoleAssignment ToModel(this UserRoleDocument document) =>
      new(document.UserId, document.RoleId);

   /// <summary>
   /// 将领域模型转换为持久化文档。
   /// </summary>
   /// <param name="assignment">用户角色关系。</param>
   /// <returns>用于存储的用户角色关系文档。</returns>
   internal static UserRoleDocument ToDocument(this UserRoleAssignment assignment) => new()
   {
      Id = PermissionKey.NewId(),
      UserId = assignment.UserId.Trim(),
      RoleId = assignment.RoleId.Trim()
   };

   /// <summary>
   /// 将持久化文档转换为领域模型。
   /// </summary>
   /// <param name="document">持久化文档对象。</param>
   /// <returns>权限判定规则。</returns>
   internal static PermissionRule ToModel(this PermissionRuleDocument document) => new(
      document.SubjectType,
      document.SubjectId,
      document.ModuleId,
      document.Effect,
      document.AppliesToDescendants);

   /// <summary>
   /// 将领域模型转换为持久化文档。
   /// </summary>
   /// <param name="rule">规则。</param>
   /// <returns>用于存储的权限规则文档。</returns>
   internal static PermissionRuleDocument ToDocument(this PermissionRule rule) => new()
   {
      Id = PermissionKey.NewId(),
      SubjectType = rule.SubjectType,
      SubjectId = rule.SubjectId.Trim(),
      ModuleId = rule.ModuleId.Trim(),
      Effect = rule.Effect,
      AppliesToDescendants = rule.AppliesToDescendants
   };

   /// <summary>
   /// 将空白字符串规范化为空值。
   /// </summary>
   /// <param name="value">待处理的值。</param>
   /// <returns>去除空白的文本；原值为空白时为 null。</returns>
   private static string? NullIfWhiteSpace(string? value) =>
      string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
