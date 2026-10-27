using System.Collections.ObjectModel;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>
/// 模块树节点，仅负责配置界面展示，不参与权限计算或数据库序列化。
/// </summary>
public sealed class ModuleTreeItemViewModel
{
   /// <summary>
   /// 初始化 ModuleTreeItemViewModel 实例。
   /// </summary>
   /// <param name="module">权限模块。</param>
   internal ModuleTreeItemViewModel(ModuleDefinition module)
   {
      Module = module;
   }

   /// <summary>
   /// 对应的领域模块。
   /// </summary>
   public ModuleDefinition Module { get; }

   /// <summary>
   /// 子模块集合。
   /// </summary>
   public ObservableCollection<ModuleTreeItemViewModel> Children { get; } = new();

   /// <summary>
   /// 树节点主标题。
   /// </summary>
   public string Name => Module.Name;

   /// <summary>
   /// 树节点辅助编码。
   /// </summary>
   public string Code => Module.Code;
}
