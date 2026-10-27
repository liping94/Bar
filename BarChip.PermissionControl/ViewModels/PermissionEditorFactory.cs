using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>
/// 将模块树和权限规则转换为可编辑的扁平表格。
/// </summary>
internal static class PermissionEditorFactory
{
   /// <summary>
   /// 根据输入配置创建实例。
   /// </summary>
   /// <param name="modules">模块集合。</param>
   /// <param name="rules">配置规则。</param>
   /// <param name="effectiveAccess">查询模块实际权限的回调。</param>
   /// <returns>用于编辑模块权限的条目集合。</returns>
   internal static IReadOnlyList<ModulePermissionItemViewModel> Create(
      IReadOnlyList<ModuleDefinition> modules,
      IReadOnlyList<PermissionRule> rules,
      Func<ModuleDefinition, bool?> effectiveAccess)
   {
      var rulesByModuleId = rules
         .GroupBy(rule => rule.ModuleId, PermissionKey.Comparer)
         .ToDictionary(group => group.Key, group => group.Last(), PermissionKey.Comparer);
      var modulesById = modules.ToDictionary(module => module.Id, PermissionKey.Comparer);

      return modules
         .OrderBy(module => BuildSortPath(module, modulesById), PermissionKey.Comparer)
         .Select(module =>
         {
            rulesByModuleId.TryGetValue(module.Id, out var rule);
            var mode = rule?.Effect switch
            {
               PermissionEffect.Allow => PermissionAssignmentMode.Allow,
               PermissionEffect.Deny => PermissionAssignmentMode.Deny,
               _ => PermissionAssignmentMode.Unset
            };

            return new ModulePermissionItemViewModel(
               module,
               BuildDisplayPath(module, modulesById),
               mode,
               rule?.AppliesToDescendants ?? false,
               effectiveAccess(module));
         })
         .ToArray();
   }

   /// <summary>
   /// 转换为配置规则。
   /// </summary>
   /// <param name="subjectType">权限主体类型。</param>
   /// <param name="subjectId">权限主体标识。</param>
   /// <param name="items">条目集合。</param>
   /// <returns>权限判定规则集合。</returns>
   internal static IReadOnlyList<PermissionRule> ToRules(
      PermissionSubjectType subjectType,
      string subjectId,
      IEnumerable<ModulePermissionItemViewModel> items) =>
      items
         .Where(item => item.Mode != PermissionAssignmentMode.Unset)
         .Select(item => new PermissionRule(
            subjectType,
            subjectId,
            item.Module.Id,
            item.Mode == PermissionAssignmentMode.Allow
               ? PermissionEffect.Allow
               : PermissionEffect.Deny,
            item.AppliesToDescendants))
         .ToArray();

   /// <summary>
   /// 创建树形结构。
   /// </summary>
   /// <param name="items">条目集合。</param>
   /// <returns>用于配置权限的树节点集合。</returns>
   internal static IReadOnlyList<ModulePermissionNodeViewModel> CreateTree(
      IEnumerable<ModulePermissionItemViewModel> items)
   {
      var orderedItems = items.ToArray();
      var nodesById = orderedItems.ToDictionary(
         item => item.Module.Id,
         item => new ModulePermissionNodeViewModel(item),
         PermissionKey.Comparer);
      var roots = new List<ModulePermissionNodeViewModel>();

      foreach (var item in orderedItems)
      {
         var node = nodesById[item.Module.Id];
         if (!string.IsNullOrWhiteSpace(item.Module.ParentId) &&
             nodesById.TryGetValue(item.Module.ParentId, out var parent))
         {
            parent.Children.Add(node);
         }
         else
         {
            roots.Add(node);
         }
      }

      foreach (var root in roots)
         root.RefreshTreeState(0);

      return roots;
   }

   /// <summary>
   /// 构建界面说明文字路径。
   /// </summary>
   /// <param name="module">权限模块。</param>
   /// <param name="modulesById">按标识建立的模块索引。</param>
   /// <returns>界面说明文字路径。</returns>
   private static string BuildDisplayPath(
      ModuleDefinition module,
      IReadOnlyDictionary<string, ModuleDefinition> modulesById)
   {
      var names = new Stack<string>();
      var current = module;

      while (true)
      {
         names.Push(current.Name);
         if (string.IsNullOrWhiteSpace(current.ParentId) ||
             !modulesById.TryGetValue(current.ParentId, out current!))
         {
            return string.Join(" / ", names);
         }
      }
   }

   /// <summary>
   /// 生成权限节点的层级排序路径。
   /// </summary>
   /// <param name="module">权限模块。</param>
   /// <param name="modulesById">按标识建立的模块索引。</param>
   /// <returns>权限节点的层级排序路径。</returns>
   private static string BuildSortPath(
      ModuleDefinition module,
      IReadOnlyDictionary<string, ModuleDefinition> modulesById)
   {
      var segments = new Stack<string>();
      var current = module;

      while (true)
      {
         // 固定宽度排序段保证同级 SortOrder 在字符串排序中仍保持数值顺序。
         segments.Push($"{(long)current.SortOrder - int.MinValue:D10}:{current.Name}:{current.Id}");
         if (string.IsNullOrWhiteSpace(current.ParentId) ||
             !modulesById.TryGetValue(current.ParentId, out current!))
         {
            return string.Join("/", segments);
         }
      }
   }
}
