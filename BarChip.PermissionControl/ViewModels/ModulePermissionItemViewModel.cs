using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Models;
using Prism.Mvvm;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>
/// 用户或角色权限表中的一行模块配置。
/// </summary>
public sealed class ModulePermissionItemViewModel : BindableBase
{
   private PermissionAssignmentMode _mode;
   private bool _appliesToDescendants;

   /// <summary>
   /// 初始化 ModulePermissionItemViewModel 实例。
   /// </summary>
   /// <param name="module">权限模块。</param>
   /// <param name="modulePath">权限模块路径。</param>
   /// <param name="mode">执行或显示模式。</param>
   /// <param name="appliesToDescendants">权限规则是否向后代模块继承。</param>
   /// <param name="isEffectiveAllowed">当前模块的实际允许状态。</param>
   internal ModulePermissionItemViewModel(
      ModuleDefinition module,
      string modulePath,
      PermissionAssignmentMode mode,
      bool appliesToDescendants,
      bool? isEffectiveAllowed)
   {
      Module = module;
      ModulePath = modulePath;
      _mode = mode;
      _appliesToDescendants = appliesToDescendants;
      IsEffectiveAllowed = isEffectiveAllowed;
   }

   /// <summary>
   /// 模块定义。
   /// </summary>
   public ModuleDefinition Module { get; }

   /// <summary>
   /// 包含父级名称的完整模块路径。
   /// </summary>
   public string ModulePath { get; }

   /// <summary>
   /// 当前主体保存的直接规则状态。
   /// </summary>
   public PermissionAssignmentMode Mode
   {
      get => _mode;
      set
      {
         if (!SetProperty(ref _mode, value))
            return;

         // 未设置不会生成数据库规则，因此也不应保留“包含后代”标记。
         if (value == PermissionAssignmentMode.Unset)
            AppliesToDescendants = false;

         RaisePropertyChanged(nameof(CanApplyToDescendants));
      }
   }

   /// <summary>
   /// 规则是否向下作用到所有后代模块。
   /// </summary>
   public bool AppliesToDescendants
   {
      get => _appliesToDescendants;
      set => SetProperty(ref _appliesToDescendants, value);
   }

   /// <summary>
   /// 当前行是否允许配置向下继承。操作节点不能有子节点，因此不允许继承。
   /// </summary>
   public bool CanApplyToDescendants =>
      Mode != PermissionAssignmentMode.Unset && Module.Type != ModuleType.Action;

   /// <summary>
   /// 当前数据库快照下的最终权限；角色编辑页没有具体用户时为 null。
   /// </summary>
   public bool? IsEffectiveAllowed { get; }
}
