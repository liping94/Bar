using LiteDB;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>
/// LiteDB 用户角色关系文档。
/// </summary>
internal sealed class UserRoleDocument
{
   /// <summary>
   /// 稳定标识。
   /// </summary>
   [BsonId]
   public string Id { get; set; } = string.Empty;

   /// <summary>
   /// 用户标识。
   /// </summary>
   public string UserId { get; set; } = string.Empty;

   /// <summary>
   /// 角色标识。
   /// </summary>
   public string RoleId { get; set; } = string.Empty;
}
