namespace BarChip.PermissionControl.Models;

/// <summary>
/// 用户与角色的多对多关系。
/// </summary>
/// <param name="UserId">用户 Id。</param>
/// <param name="RoleId">角色 Id。</param>
public sealed record UserRoleAssignment(string UserId, string RoleId);
