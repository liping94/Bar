using LiteDB;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>LiteDB 角色文档。</summary>
internal sealed class RoleDocument
{
   [BsonId]
   public string Id { get; set; } = string.Empty;

   public string Name { get; set; } = string.Empty;

   public string? Description { get; set; }

   public bool IsEnabled { get; set; }
}
