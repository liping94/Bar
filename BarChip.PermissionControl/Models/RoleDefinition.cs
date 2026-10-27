namespace BarChip.PermissionControl.Models;

/// <summary>
/// 角色定义。停用角色的所有权限规则都会被忽略。
/// </summary>
/// <param name="Id">稳定标识。</param>
/// <param name="Name">名称。</param>
/// <param name="Description">描述信息。</param>
/// <param name="IsEnabled">是否启用。</param>
public sealed record RoleDefinition(
   string Id,
   string Name,
   string? Description = null,
   bool IsEnabled = true);
