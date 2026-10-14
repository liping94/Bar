using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>
/// 集中维护领域模型和数据库文档之间的映射，避免映射代码散落在仓储方法中。
/// </summary>
internal static class PermissionDocumentMapper
{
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

   internal static RoleDefinition ToModel(this RoleDocument document) => new(
      document.Id,
      document.Name,
      document.Description,
      document.IsEnabled);

   internal static RoleDocument ToDocument(this RoleDefinition role) => new()
   {
      Id = role.Id.Trim(),
      Name = role.Name.Trim(),
      Description = NullIfWhiteSpace(role.Description),
      IsEnabled = role.IsEnabled
   };

   internal static UserRoleAssignment ToModel(this UserRoleDocument document) =>
      new(document.UserId, document.RoleId);

   internal static UserRoleDocument ToDocument(this UserRoleAssignment assignment) => new()
   {
      Id = PermissionKey.NewId(),
      UserId = assignment.UserId.Trim(),
      RoleId = assignment.RoleId.Trim()
   };

   internal static PermissionRule ToModel(this PermissionRuleDocument document) => new(
      document.SubjectType,
      document.SubjectId,
      document.ModuleId,
      document.Effect,
      document.AppliesToDescendants);

   internal static PermissionRuleDocument ToDocument(this PermissionRule rule) => new()
   {
      Id = PermissionKey.NewId(),
      SubjectType = rule.SubjectType,
      SubjectId = rule.SubjectId.Trim(),
      ModuleId = rule.ModuleId.Trim(),
      Effect = rule.Effect,
      AppliesToDescendants = rule.AppliesToDescendants
   };

   private static string? NullIfWhiteSpace(string? value) =>
      string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
