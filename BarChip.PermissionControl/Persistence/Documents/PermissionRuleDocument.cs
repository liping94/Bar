using LiteDB;
using BarChip.PermissionControl.Enums;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>
/// LiteDB 权限规则文档。
/// </summary>
internal sealed class PermissionRuleDocument
{
   /// <summary>
   /// 稳定标识。
   /// </summary>
   [BsonId]
   public string Id { get; set; } = string.Empty;

   /// <summary>
   /// 权限主体类型。
   /// </summary>
   public PermissionSubjectType SubjectType { get; set; }

   /// <summary>
   /// 权限主体标识。
   /// </summary>
   public string SubjectId { get; set; } = string.Empty;

   /// <summary>
   /// 权限模块标识。
   /// </summary>
   public string ModuleId { get; set; } = string.Empty;

   /// <summary>
   /// 允许或拒绝的权限效果。
   /// </summary>
   public PermissionEffect Effect { get; set; }

   /// <summary>
   /// 权限规则是否向后代模块继承。
   /// </summary>
   public bool AppliesToDescendants { get; set; }
}
