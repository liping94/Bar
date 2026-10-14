using LiteDB;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>LiteDB 用户角色关系文档。</summary>
internal sealed class UserRoleDocument
{
   [BsonId]
   public string Id { get; set; } = string.Empty;

   public string UserId { get; set; } = string.Empty;

   public string RoleId { get; set; } = string.Empty;
}
