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
/// <remarks>
/// XAML 和 HandyControl 弹窗通过无参构造函数创建本类型。运行时会优先使用
/// <see cref="PermissionControlRuntime.ConfigureStore"/> 显式配置的仓储，未配置时
/// 再从 Prism 容器解析 <see cref="IPermissionStore"/>。
/// </remarks>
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
   public PermissionManagementViewModel(IPermissionStore store)
   {
      Initialize(store);
   }

   /// <summary>模块配置页 ViewModel。</summary>
   public ModuleManagementViewModel Modules { get; private set; } = null!;

   /// <summary>用户角色页 ViewModel。</summary>
   public UserPermissionManagementViewModel Users { get; private set; } = null!;

   /// <summary>角色权限页 ViewModel。</summary>
   public RolePermissionManagementViewModel Roles { get; private set; } = null!;

   /// <inheritdoc />
   public bool Result { get; set; }

   /// <inheritdoc />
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

   private void Initialize(IPermissionStore store)
   {
      ArgumentNullException.ThrowIfNull(store);
      Modules = new ModuleManagementViewModel(store);
      Users = new UserPermissionManagementViewModel(store);
      Roles = new RolePermissionManagementViewModel(store);
   }
}
