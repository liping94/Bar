namespace BarChip.PermissionControl.Models;

/// <summary>
/// 角色定义。停用角色的所有权限规则都会被忽略。
/// </summary>
/// <param name="Id">角色主键。</param>
/// <param name="Name">唯一角色名称。</param>
/// <param name="Description">角色职责说明。</param>
/// <param name="IsEnabled">是否参与权限计算。</param>
public sealed record RoleDefinition(
   string Id,
   string Name,
   string? Description = null,
   bool IsEnabled = true);
