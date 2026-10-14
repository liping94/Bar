using BarChip.PermissionControl.Models;
using Prism.Mvvm;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>
/// 用户编辑页中的可勾选角色项。
/// </summary>
public sealed class RoleAssignmentItemViewModel : BindableBase
{
   private bool _isAssigned;

   internal RoleAssignmentItemViewModel(RoleDefinition role, bool isAssigned)
   {
      Role = role;
      _isAssigned = isAssigned;
   }

   /// <summary>角色定义。</summary>
   public RoleDefinition Role { get; }

   /// <summary>当前用户是否关联该角色。</summary>
   public bool IsAssigned
   {
      get => _isAssigned;
      set => SetProperty(ref _isAssigned, value);
   }
}
