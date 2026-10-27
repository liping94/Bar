namespace BarChip.PermissionControl.Internal;

/// <summary>
/// 集中定义权限标识比较规则，避免不同层对大小写采用不同策略。
/// </summary>
internal static class PermissionKey
{
   /// <summary>
   /// 用户 Id、角色 Id、模块 Id 和模块编码均不区分大小写。
   /// </summary>
   internal static StringComparer Comparer { get; } = StringComparer.OrdinalIgnoreCase;

   /// <summary>
   /// 为新实体生成不带分隔符的数据库主键。
   /// </summary>
   /// <returns>不带分隔符的新实体标识。</returns>
   internal static string NewId() => Guid.NewGuid().ToString("N");
}
