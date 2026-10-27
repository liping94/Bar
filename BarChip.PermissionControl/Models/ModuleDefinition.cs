using BarChip.PermissionControl.Enums;

namespace BarChip.PermissionControl.Models;

/// <summary>
/// 描述一项可以授权的模块。模块通过 <see cref="ParentId" /> 组成任意深度的功能树。
/// </summary>
/// <param name="Id">稳定标识。</param>
/// <param name="Code">权限模块编码。</param>
/// <param name="Name">名称。</param>
/// <param name="Type">类型。</param>
/// <param name="ParentId">父级模块标识。</param>
/// <param name="NavigationTarget">导航目标。</param>
/// <param name="IconKey">图标资源键。</param>
/// <param name="Description">描述信息。</param>
/// <param name="SortOrder">排序序号。</param>
/// <param name="IsEnabled">是否启用。</param>
public sealed record ModuleDefinition(
   string Id,
   string Code,
   string Name,
   ModuleType Type,
   string? ParentId = null,
   string? NavigationTarget = null,
   string? IconKey = null,
   string? Description = null,
   int SortOrder = 0,
   bool IsEnabled = true);
