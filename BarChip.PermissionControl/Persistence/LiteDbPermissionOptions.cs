using System.IO;
using LiteDB;
using BarChip.PermissionControl.Enums;

namespace BarChip.PermissionControl.Persistence;

/// <summary>
/// LiteDB 权限数据库连接配置。
/// </summary>
public sealed class LiteDbPermissionOptions
{
   /// <summary>
   /// 创建权限数据库配置。
   /// </summary>
   /// <param name="databasePath">数据库文件路径，也可使用 LiteDB 的 :memory: 或 :temp:。</param>
   /// <param name="connectionMode">桌面程序通常使用 Direct。</param>
   /// <param name="password">可选数据库密码；不要把真实密码写死在源码中。</param>
   /// <param name="collections">可选集合名映射。</param>
   public LiteDbPermissionOptions(
      string databasePath,
      LiteDbConnectionMode connectionMode = LiteDbConnectionMode.Direct,
      string? password = null,
      PermissionCollectionNames? collections = null)
   {
      if (string.IsNullOrWhiteSpace(databasePath))
         throw new ArgumentException("Database path cannot be empty.", nameof(databasePath));
      if (!Enum.IsDefined(typeof(LiteDbConnectionMode), connectionMode))
         throw new ArgumentOutOfRangeException(nameof(connectionMode));

      DatabasePath = NormalizeDatabasePath(databasePath);
      ConnectionMode = connectionMode;
      Password = password;
      Collections = collections ?? new PermissionCollectionNames();
      Collections.Validate();
   }

   /// <summary>
   /// 数据库文件绝对路径或 LiteDB 特殊内存路径。
   /// </summary>
   public string DatabasePath { get; }

   /// <summary>
   /// 数据库连接方式。
   /// </summary>
   public LiteDbConnectionMode ConnectionMode { get; }

   /// <summary>
   /// 可选数据库密码。
   /// </summary>
   public string? Password { get; }

   /// <summary>
   /// 集合名称映射。
   /// </summary>
   public PermissionCollectionNames Collections { get; }

   /// <summary>
   /// 创建数据库连接字符串。
   /// </summary>
   /// <returns>已规范化的 LiteDB 连接配置。</returns>
   internal ConnectionString CreateConnectionString() => new()
   {
      Filename = DatabasePath,
      Password = Password,
      Connection = ConnectionMode == LiteDbConnectionMode.Shared
         ? ConnectionType.Shared
         : ConnectionType.Direct
   };

   /// <summary>
   /// 规范化权限数据库文件的完整路径。
   /// </summary>
   /// <param name="databasePath">数据库文件路径。</param>
   /// <returns>权限数据库文件的完整路径。</returns>
   private static string NormalizeDatabasePath(string databasePath)
   {
      var trimmedPath = databasePath.Trim();
      if (trimmedPath.StartsWith(':') && trimmedPath.EndsWith(':'))
         return trimmedPath;

      return Path.GetFullPath(trimmedPath);
   }
}
