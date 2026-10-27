using LiteDB;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>
/// LiteDB 用户文档。
/// </summary>
internal sealed class UserDocument
{
   /// <summary>
   /// 稳定标识。
   /// </summary>
   [BsonId]
   public string Id { get; set; } = string.Empty;

   /// <summary>
   /// 用户登录名。
   /// </summary>
   public string UserName { get; set; } = string.Empty;

   /// <summary>
   /// 显示名称。
   /// </summary>
   public string? DisplayName { get; set; }

   /// <summary>
   /// 是否启用。
   /// </summary>
   public bool IsEnabled { get; set; }

   /// <summary>
   /// 是否为超级管理员。
   /// </summary>
   public bool IsSuperAdministrator { get; set; }

   /// <summary>
   /// 密码哈希值。
   /// </summary>
   public string? PasswordHash { get; set; }

   /// <summary>
   /// 密码哈希使用的随机盐。
   /// </summary>
   public string? PasswordSalt { get; set; }
}
