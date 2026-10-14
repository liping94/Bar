namespace BarChip.PermissionControl.Enums;

/// <summary>
/// 配置界面使用的三态权限值。
/// </summary>
public enum PermissionAssignmentMode
{
   /// <summary>
   /// 不为当前用户或角色保存直接规则，继续使用其他规则或默认拒绝。
   /// </summary>
   Unset = 0,

   /// <summary>
   /// 保存一条允许规则。
   /// </summary>
   Allow = 1,

   /// <summary>
   /// 保存一条显式拒绝规则。
   /// </summary>
   Deny = 2
}
