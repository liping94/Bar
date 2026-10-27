using BarChip.PermissionControl.Enums;

namespace BarChip.PermissionControl.Models;

/// <summary>
/// 一条会持久化到数据库的用户或角色模块授权关系。
/// </summary>
/// <param name="SubjectType">权限主体类型。</param>
/// <param name="SubjectId">权限主体标识。</param>
/// <param name="ModuleId">权限模块标识。</param>
/// <param name="Effect">允许或拒绝的权限效果。</param>
/// <param name="AppliesToDescendants">权限规则是否向后代模块继承。</param>
public sealed record PermissionRule(
   PermissionSubjectType SubjectType,
   string SubjectId,
   string ModuleId,
   PermissionEffect Effect,
   bool AppliesToDescendants = false);
