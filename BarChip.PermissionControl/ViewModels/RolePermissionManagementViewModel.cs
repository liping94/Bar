using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;
using Prism.Mvvm;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>
/// 角色资料和角色模块权限配置页。
/// </summary>
public partial class RolePermissionManagementViewModel : BindableBase
{
   private readonly IPermissionStore _store;
   private RoleDefinition? _selectedRole;
   private string _roleId = string.Empty;
   private string _name = string.Empty;
   private string? _description;
   private bool _isEnabled = true;
   private bool _isEditorEnabled;
   private bool _isPersistedRole;
   private string? _errorMessage;

   /// <summary>创建角色权限管理 ViewModel。</summary>
   public RolePermissionManagementViewModel(IPermissionStore store)
   {
      _store = store ?? throw new ArgumentNullException(nameof(store));
      ReloadCore();
   }

   /// <summary>数据库角色列表。</summary>
   public ObservableCollection<RoleDefinition> Roles { get; } = new();

   /// <summary>当前角色的模块权限表。</summary>
   public ObservableCollection<ModulePermissionItemViewModel> Permissions { get; } = new();

   /// <summary>当前角色的模块权限树。</summary>
   public ObservableCollection<ModulePermissionNodeViewModel> PermissionRoots { get; } = new();

   /// <summary>当前选择角色。</summary>
   public RoleDefinition? SelectedRole
   {
      get => _selectedRole;
      set
      {
         if (!SetProperty(ref _selectedRole, value) || value is null)
            return;

         LoadRole(value);
      }
   }

   /// <summary>角色 Id。</summary>
   public string RoleId
   {
      get => _roleId;
      private set => SetProperty(ref _roleId, value);
   }

   /// <summary>唯一角色名称。</summary>
   public string Name
   {
      get => _name;
      set => SetProperty(ref _name, value);
   }

   /// <summary>角色职责说明。</summary>
   public string? Description
   {
      get => _description;
      set => SetProperty(ref _description, value);
   }

   /// <summary>角色是否启用。</summary>
   public bool IsEnabled
   {
      get => _isEnabled;
      set => SetProperty(ref _isEnabled, value);
   }

   /// <summary>角色资料编辑区是否启用。</summary>
   public bool IsEditorEnabled
   {
      get => _isEditorEnabled;
      private set
      {
         if (SetProperty(ref _isEditorEnabled, value))
            SaveRoleCommand.NotifyCanExecuteChanged();
      }
   }

   /// <summary>当前角色是否已经保存到数据库。</summary>
   public bool IsPersistedRole
   {
      get => _isPersistedRole;
      private set
      {
         if (SetProperty(ref _isPersistedRole, value))
         {
            SavePermissionsCommand.NotifyCanExecuteChanged();
            DeleteSelectedRoleCommand.NotifyCanExecuteChanged();
         }
      }
   }

   /// <summary>最后一次数据库操作错误。</summary>
   public string? ErrorMessage
   {
      get => _errorMessage;
      private set => SetProperty(ref _errorMessage, value);
   }

   /// <summary>删除当前角色；调用前应由界面确认。</summary>
   [RelayCommand(CanExecute = nameof(CanDeleteSelectedRole))]
   private void DeleteSelectedRole()
   {
      if (!IsPersistedRole)
         return;

      if (!PermissionConfirmation.Confirm("确定删除当前角色及其全部用户关联和角色权限吗？"))
         return;

      ExecuteDatabaseAction(() =>
      {
         _store.DeleteRole(RoleId);
         ReloadCore();
      });
   }

   private bool CanDeleteSelectedRole() => IsPersistedRole;

   /// <summary>开始录入新角色。</summary>
   [RelayCommand]
   private void New()
   {
      SelectedRole = null;
      RoleId = PermissionKey.NewId();
      Name = string.Empty;
      Description = null;
      IsEnabled = true;
      IsEditorEnabled = true;
      IsPersistedRole = false;
      Permissions.Clear();
      PermissionRoots.Clear();
      ErrorMessage = null;
   }

   /// <summary>保存角色基本资料。</summary>
   [RelayCommand(CanExecute = nameof(CanSaveRole))]
   private void SaveRole()
   {
      var wasPersisted = IsPersistedRole;
      var role = new RoleDefinition(RoleId, Name, Description, IsEnabled);
      ExecuteDatabaseAction(() =>
      {
         _store.UpsertRole(role);
         if (wasPersisted)
            RefreshRoleListPreservingPermissions(role);
         else
            ReloadCore(role.Id);
      });
   }

   private bool CanSaveRole() => IsEditorEnabled;

   /// <summary>保存角色模块权限。</summary>
   [RelayCommand(CanExecute = nameof(CanSavePermissions))]
   private void SavePermissions()
   {
      var rules = PermissionEditorFactory.ToRules(
         PermissionSubjectType.Role,
         RoleId,
         Permissions);

      ExecuteDatabaseAction(() =>
      {
         _store.ReplaceRolePermissions(RoleId, rules);
         LoadPermissions();
      });
   }

   private bool CanSavePermissions() => IsPersistedRole;

   /// <summary>重新读取角色及其权限。</summary>
   [RelayCommand]
   private void Reload() => ReloadCore();

   private void ReloadCore(string? selectedRoleId = null)
   {
      ErrorMessage = null;
      var roles = _store.GetRoles();
      Roles.Clear();
      foreach (var role in roles)
         Roles.Add(role);

      var selected = !string.IsNullOrWhiteSpace(selectedRoleId)
         ? roles.FirstOrDefault(role => PermissionKey.Comparer.Equals(role.Id, selectedRoleId))
         : roles.FirstOrDefault();

      // 先清空选择，确保刷新同一角色时也会重新读取权限。
      SelectedRole = null;
      SelectedRole = selected;
      if (selected is null)
         ClearEditor();
   }

   private void LoadRole(RoleDefinition role)
   {
      RoleId = role.Id;
      Name = role.Name;
      Description = role.Description;
      IsEnabled = role.IsEnabled;
      IsEditorEnabled = true;
      IsPersistedRole = true;
      ErrorMessage = null;
      LoadPermissions();
   }

   private void LoadPermissions()
   {
      var modules = _store.GetModules();
      var rules = _store.GetPermissionRules(PermissionSubjectType.Role, RoleId);

      Permissions.Clear();
      foreach (var item in PermissionEditorFactory.Create(modules, rules, _ => null))
         Permissions.Add(item);

      PermissionRoots.Clear();
      foreach (var root in PermissionEditorFactory.CreateTree(Permissions))
         PermissionRoots.Add(root);
   }

   private void ClearEditor()
   {
      SelectedRole = null;
      RoleId = string.Empty;
      Name = string.Empty;
      Description = null;
      IsEnabled = true;
      IsEditorEnabled = false;
      IsPersistedRole = false;
      Permissions.Clear();
      PermissionRoots.Clear();
   }

   private void RefreshRoleListPreservingPermissions(RoleDefinition savedRole)
   {
      var roles = _store.GetRoles();

      Roles.Clear();
      foreach (var role in roles)
         Roles.Add(role);

      var selected = roles.FirstOrDefault(role =>
         PermissionKey.Comparer.Equals(role.Id, savedRole.Id)) ?? savedRole;

      RoleId = selected.Id;
      Name = selected.Name;
      Description = selected.Description;
      IsEnabled = selected.IsEnabled;
      IsEditorEnabled = true;
      IsPersistedRole = true;

      SelectedRole = null;
      SetProperty(ref _selectedRole, selected, nameof(SelectedRole));
   }

   private void ExecuteDatabaseAction(Action action)
   {
      try
      {
         ErrorMessage = null;
         action();
      }
      catch (Exception exception)
      {
         ErrorMessage = exception.Message;
      }
   }
}
