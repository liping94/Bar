using BarChip.PermissionControl.Enums;

namespace BarChip.PermissionControl.Models;

/// <summary>
/// 一条会持久化到数据库的用户或角色模块授权关系。
/// </summary>
/// <param name="SubjectType">授权主体是用户还是角色。</param>
/// <param name="SubjectId">用户 Id 或角色 Id。</param>
/// <param name="ModuleId">模块 Id。</param>
/// <param name="Effect">允许或拒绝。</param>
/// <param name="AppliesToDescendants">是否同时作用于该功能的所有后代节点。</param>
public sealed record PermissionRule(
   PermissionSubjectType SubjectType,
   string SubjectId,
   string ModuleId,
   PermissionEffect Effect,
   bool AppliesToDescendants = false);
