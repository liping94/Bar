namespace BarChip.PermissionControl.Enums;

/// <summary>
/// 权限规则的效果。拒绝规则的优先级高于允许规则。
/// </summary>
public enum PermissionEffect
{
   /// <summary>
   /// 允许访问目标模块。
   /// </summary>
   Allow = 1,

   /// <summary>
   /// 显式拒绝访问目标模块，并覆盖其他允许规则。
   /// </summary>
   Deny = 2
}
