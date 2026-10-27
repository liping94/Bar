using LiteDB;
using BarChip.PermissionControl.Enums;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>
/// LiteDB 模块文档。持久化模型与公开领域模型分离，便于以后迁移字段。
/// </summary>
internal sealed class ModuleDocument
{
   /// <summary>
   /// 稳定标识。
   /// </summary>
   [BsonId]
   public string Id { get; set; } = string.Empty;

   /// <summary>
   /// 权限模块编码。
   /// </summary>
   public string Code { get; set; } = string.Empty;

   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; set; } = string.Empty;

   /// <summary>
   /// 类型。
   /// </summary>
   public ModuleType Type { get; set; }

   /// <summary>
   /// 父级模块标识。
   /// </summary>
   public string? ParentId { get; set; }

   /// <summary>
   /// 导航目标。
   /// </summary>
   public string? NavigationTarget { get; set; }

   /// <summary>
   /// 图标资源键。
   /// </summary>
   public string? IconKey { get; set; }

   /// <summary>
   /// 描述信息。
   /// </summary>
   public string? Description { get; set; }

   /// <summary>
   /// 排序序号。
   /// </summary>
   public int SortOrder { get; set; }

   /// <summary>
   /// 是否启用。
   /// </summary>
   public bool IsEnabled { get; set; }
}
