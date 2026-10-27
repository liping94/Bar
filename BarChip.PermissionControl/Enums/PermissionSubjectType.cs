namespace BarChip.PermissionControl.Enums;

/// <summary>
/// 权限规则授予的主体类型。
/// </summary>
public enum PermissionSubjectType
{
   /// <summary>
   /// 规则直接属于某个用户。
   /// </summary>
   User = 1,

   /// <summary>
   /// 规则属于角色，由关联用户继承。
   /// </summary>
   Role = 2
}
