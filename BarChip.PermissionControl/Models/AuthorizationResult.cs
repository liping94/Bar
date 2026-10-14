using BarChip.PermissionControl.Enums;

namespace BarChip.PermissionControl.Models;

/// <summary>
/// 一次模块权限判定的结果，并保留参与判定的规则，便于审计和排查。
/// </summary>
/// <param name="IsAllowed">最终是否允许。</param>
/// <param name="Reason">最终判定原因。</param>
/// <param name="UserId">被判定用户 Id。</param>
/// <param name="ModuleCode">被判定模块编码。</param>
/// <param name="Module">找到的模块；编码不存在时为 null。</param>
/// <param name="MatchedRules">实际命中的用户和角色规则。</param>
public sealed record AuthorizationResult(
   bool IsAllowed,
   AuthorizationReason Reason,
   string UserId,
   string ModuleCode,
   ModuleDefinition? Module,
   IReadOnlyList<PermissionRule> MatchedRules);
