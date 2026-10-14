using LiteDB;
using BarChip.PermissionControl.Enums;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>LiteDB 权限规则文档。</summary>
internal sealed class PermissionRuleDocument
{
   [BsonId]
   public string Id { get; set; } = string.Empty;

   public PermissionSubjectType SubjectType { get; set; }

   public string SubjectId { get; set; } = string.Empty;

   public string ModuleId { get; set; } = string.Empty;

   public PermissionEffect Effect { get; set; }

   public bool AppliesToDescendants { get; set; }
}
