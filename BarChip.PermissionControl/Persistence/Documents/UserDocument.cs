using LiteDB;

namespace BarChip.PermissionControl.Persistence.Documents;

/// <summary>LiteDB 用户文档。</summary>
internal sealed class UserDocument
{
   [BsonId]
   public string Id { get; set; } = string.Empty;

   public string UserName { get; set; } = string.Empty;

   public string? DisplayName { get; set; }

   public bool IsEnabled { get; set; }

   public bool IsSuperAdministrator { get; set; }

   public string? PasswordHash { get; set; }

   public string? PasswordSalt { get; set; }
}
