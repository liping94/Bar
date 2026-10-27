using System.Collections.ObjectModel;
using System.Windows;
using BarChip.PermissionControl.Enums;
using Prism.Mvvm;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>
/// 角色模块权限树中的一个节点。目录节点在界面中作为可展开的 header。
/// </summary>
public sealed class ModulePermissionNodeViewModel : BindableBase
{
   private bool _isExpanded = true;
   private int _depth;

   /// <summary>
   /// 初始化 ModulePermissionNodeViewModel 实例。
   /// </summary>
   /// <param name="item">当前条目。</param>
   internal ModulePermissionNodeViewModel(ModulePermissionItemViewModel item)
   {
      Item = item ?? throw new ArgumentNullException(nameof(item));
   }

   /// <summary>
   /// 当前节点对应的可编辑权限项。
   /// </summary>
   public ModulePermissionItemViewModel Item { get; }

   /// <summary>
   /// 子模块权限节点。
   /// </summary>
   public ObservableCollection<ModulePermissionNodeViewModel> Children { get; } = new();

   /// <summary>
   /// 当前节点是否包含子模块。
   /// </summary>
   public bool HasChildren => Children.Count > 0;

   /// <summary>
   /// 当前节点是否为目录模块。
   /// </summary>
   public bool IsDirectory => Item.Module.Type == ModuleType.Directory;

   /// <summary>
   /// 节点所在树层级。
   /// </summary>
   public int Depth
   {
      get => _depth;
      private set
      {
         if (!SetProperty(ref _depth, value))
            return;

         RaisePropertyChanged(nameof(IndentMargin));
      }
   }

   /// <summary>
   /// 只作用于“模块”列内部的层级缩进。
   /// </summary>
   public Thickness IndentMargin => new(Depth * 18, 0, 0, 0);

   /// <summary>
   /// TreeView 默认展开状态。
   /// </summary>
   public bool IsExpanded
   {
      get => _isExpanded;
      set => SetProperty(ref _isExpanded, value);
   }

   /// <summary>
   /// 刷新树节点的勾选状态。
   /// </summary>
   /// <param name="depth">层级深度。</param>
   internal void RefreshTreeState(int depth)
   {
      Depth = depth;
      RaisePropertyChanged(nameof(HasChildren));

      foreach (var child in Children)
         child.RefreshTreeState(depth + 1);
   }
}
