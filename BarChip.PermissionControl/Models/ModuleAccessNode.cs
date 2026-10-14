namespace BarChip.PermissionControl.Models;

/// <summary>
/// 当前用户可见的模块树节点。
/// </summary>
/// <param name="Module">模块定义。</param>
/// <param name="CanAccess">用户能否直接访问该节点。</param>
/// <param name="Children">当前用户可见的子节点。</param>
/// <remarks>
/// 当子模块有权限而父模块没有权限时，父模块仍会作为树容器返回，
/// 但其 <see cref="CanAccess"/> 为 false，宿主程序不应导航到该父模块。
/// </remarks>
public sealed record ModuleAccessNode(
   ModuleDefinition Module,
   bool CanAccess,
   IReadOnlyList<ModuleAccessNode> Children);
