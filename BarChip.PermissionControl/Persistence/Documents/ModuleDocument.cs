using LiteDB;
using BarChip.PermissionControl.Enums;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>
/// LiteDB 模块文档。持久化模型与公开领域模型分离，便于以后迁移字段。
/// </summary>
internal sealed class ModuleDocument
{
   [BsonId]
   public string Id { get; set; } = string.Empty;

   public string Code { get; set; } = string.Empty;

   public string Name { get; set; } = string.Empty;

   public ModuleType Type { get; set; }

   public string? ParentId { get; set; }

   public string? NavigationTarget { get; set; }

   public string? IconKey { get; set; }

   public string? Description { get; set; }

   public int SortOrder { get; set; }

   public bool IsEnabled { get; set; }
}
