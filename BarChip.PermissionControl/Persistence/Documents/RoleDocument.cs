using LiteDB;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>
/// LiteDB 角色文档。
/// </summary>
internal sealed class RoleDocument
{
   /// <summary>
   /// 稳定标识。
   /// </summary>
   [BsonId]
   public string Id { get; set; } = string.Empty;

   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; set; } = string.Empty;

   /// <summary>
   /// 描述信息。
   /// </summary>
   public string? Description { get; set; }

   /// <summary>
   /// 是否启用。
   /// </summary>
   public bool IsEnabled { get; set; }
}
