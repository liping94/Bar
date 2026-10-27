using BarChip.PermissionControl.Enums;

namespace BarChip.PermissionControl.Models;

/// <summary>
/// 一次模块权限判定的结果，并保留参与判定的规则，便于审计和排查。
/// </summary>
/// <param name="IsAllowed">是否允许使用的键集合。</param>
/// <param name="Reason">权限判定原因。</param>
/// <param name="UserId">用户标识。</param>
/// <param name="ModuleCode">权限模块编码。</param>
/// <param name="Module">权限模块。</param>
/// <param name="MatchedRules">本次判定匹配的权限规则。</param>
public sealed record AuthorizationResult(
   bool IsAllowed,
   AuthorizationReason Reason,
   string UserId,
   string ModuleCode,
   ModuleDefinition? Module,
   IReadOnlyList<PermissionRule> MatchedRules);
