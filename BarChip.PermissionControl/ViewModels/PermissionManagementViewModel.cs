using System.ComponentModel;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using BarChip.PermissionControl.Abstractions;
using Prism.Mvvm;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>
/// 权限管理弹窗的根 ViewModel。
/// </summary>
public partial class PermissionManagementViewModel : BindableBase, IDialogResultable<bool>
{
   /// <summary>
   /// 供 XAML 和 HandyControl 对话框创建。
   /// </summary>
   public PermissionManagementViewModel()
   {
      // 设计器不具备 Prism 运行时容器，保持空数据上下文即可。
      if (DesignerProperties.GetIsInDesignMode(new DependencyObject()))
         return;

      Initialize(PermissionControlRuntime.ResolveStore());
   }

   /// <summary>
   /// 供单元测试、预览宿主或非 Prism 应用显式传入仓储。
   /// </summary>
   /// <param name="store">持久化存储。</param>
   public PermissionManagementViewModel(IPermissionStore store)
   {
      Initialize(store);
   }

   /// <summary>
   /// 模块配置页 ViewModel。
   /// </summary>
   public ModuleManagementViewModel Modules { get; private set; } = null!;

   /// <summary>
   /// 用户角色页 ViewModel。
   /// </summary>
   public UserPermissionManagementViewModel Users { get; private set; } = null!;

   /// <summary>
   /// 角色权限页 ViewModel。
   /// </summary>
   public RolePermissionManagementViewModel Roles { get; private set; } = null!;

   /// <summary>
   /// 操作结果。
   /// </summary>
   public bool Result { get; set; }

   /// <summary>
   /// 关闭窗口的回调。
   /// </summary>
   public Action? CloseAction { get; set; }

   /// <summary>
   /// 确认并关闭权限管理弹窗。
   /// </summary>
   [RelayCommand]
   private void Sure()
   {
      Result = true;
      CloseAction?.Invoke();
   }

   /// <summary>
   /// 关闭弹窗，不修改对话框结果。
   /// </summary>
   [RelayCommand]
   private void Cancel()
   {
      CloseAction?.Invoke();
   }

   /// <summary>
   /// 初始化当前对象的编辑或运行状态。
   /// </summary>
   /// <param name="store">持久化存储。</param>
   private void Initialize(IPermissionStore store)
   {
      ArgumentNullException.ThrowIfNull(store);
      Modules = new ModuleManagementViewModel(store);
      Users = new UserPermissionManagementViewModel(store);
      Roles = new RolePermissionManagementViewModel(store);
   }
}
