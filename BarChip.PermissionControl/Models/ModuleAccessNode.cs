namespace BarChip.PermissionControl.Models;

/// <summary>
/// 当前用户可见的模块树节点。
/// </summary>
/// <param name="Module">权限模块。</param>
/// <param name="CanAccess">是否允许操作权限。</param>
/// <param name="Children">子级对象集合。</param>
public sealed record ModuleAccessNode(
   ModuleDefinition Module,
   bool CanAccess,
   IReadOnlyList<ModuleAccessNode> Children);
