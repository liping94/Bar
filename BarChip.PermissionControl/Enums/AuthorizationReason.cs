namespace BarChip.PermissionControl.Enums;

/// <summary>
/// 权限判定原因。
/// </summary>
public enum AuthorizationReason
{
   /// <summary>
   /// 命中允许规则。
   /// </summary>
   AllowedByRule = 1,

   /// <summary>
   /// 启用的超级管理员直接通过判定。
   /// </summary>
   SuperAdministrator = 2,

   /// <summary>
   /// 数据库中不存在指定用户。
   /// </summary>
   UserNotFound = 3,

   /// <summary>
   /// 用户已停用。
   /// </summary>
   UserDisabled = 4,

   /// <summary>
   /// 数据库中不存在指定模块编码。
   /// </summary>
   ModuleNotFound = 5,

   /// <summary>
   /// 模块自身或其任一父模块已停用。
   /// </summary>
   ModuleDisabled = 6,

   /// <summary>
   /// 命中了用户或角色的显式拒绝规则。
   /// </summary>
   ExplicitlyDenied = 7,

   /// <summary>
   /// 没有拒绝规则，但也没有任何允许规则。
   /// </summary>
   NoAllowRule = 8
}
