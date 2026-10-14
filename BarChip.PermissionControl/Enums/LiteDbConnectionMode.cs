namespace BarChip.PermissionControl.Enums;

/// <summary>
/// LiteDB 数据文件的连接方式。
/// </summary>
public enum LiteDbConnectionMode
{
   /// <summary>
   /// 应用生命周期内独占并持续打开文件，性能最好，适合普通桌面应用。
   /// </summary>
   Direct = 1,

   /// <summary>
   /// 每次操作按需打开文件，允许多个进程共享，但开销更高。
   /// </summary>
   Shared = 2
}
