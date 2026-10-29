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

   /// <summary>
   /// 创建角色权限管理 ViewModel。
   /// </summary>
   /// <param name="store">持久化存储。</param>
   public RolePermissionManagementViewModel(IPermissionStore store)
   {
      _store = store ?? throw new ArgumentNullException(nameof(store));
      ReloadCore();
   }

   /// <summary>
   /// 数据库角色列表。
   /// </summary>
   public ObservableCollection<RoleDefinition> Roles { get; } = new();

   /// <summary>
   /// 当前角色的模块权限表。
   /// </summary>
   public ObservableCollection<ModulePermissionItemViewModel> Permissions { get; } = new();

   /// <summary>
   /// 当前角色的模块权限树。
   /// </summary>
   public ObservableCollection<ModulePermissionNodeViewModel> PermissionRoots { get; } = new();

   /// <summary>
   /// 当前选择角色。
   /// </summary>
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

   /// <summary>
   /// 角色 Id。
   /// </summary>
   public string RoleId
   {
      get => _roleId;
      private set => SetProperty(ref _roleId, value);
   }

   /// <summary>
   /// 唯一角色名称。
   /// </summary>
   public string Name
   {
      get => _name;
      set => SetProperty(ref _name, value);
   }

   /// <summary>
   /// 角色职责说明。
   /// </summary>
   public string? Description
   {
      get => _description;
      set => SetProperty(ref _description, value);
   }

   /// <summary>
   /// 角色是否启用。
   /// </summary>
   public bool IsEnabled
   {
      get => _isEnabled;
      set => SetProperty(ref _isEnabled, value);
   }

   /// <summary>
   /// 角色资料编辑区是否启用。
   /// </summary>
   public bool IsEditorEnabled
   {
      get => _isEditorEnabled;
      private set
      {
         if (SetProperty(ref _isEditorEnabled, value))
            SaveRoleCommand.NotifyCanExecuteChanged();
      }
   }

   /// <summary>
   /// 当前角色是否已经保存到数据库。
   /// </summary>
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

   /// <summary>
   /// 最后一次数据库操作错误。
   /// </summary>
   public string? ErrorMessage
   {
      get => _errorMessage;
      private set => SetProperty(ref _errorMessage, value);
   }

   /// <summary>
   /// 删除当前角色；调用前应由界面确认。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanDeleteSelectedRole))]
   private async Task DeleteSelectedRole()
   {
      if (!IsPersistedRole)
         return;

      var selected = RoleId;
      if (!await PermissionConfirmation.ConfirmAsync(BarChip.Language.LangService.Instance.GetValue("UiDeleteThisRoleAllUserAssignmentsAndItsPermissions")))
         return;

      if (!Equals(selected, RoleId)) return;
      ExecuteDatabaseAction(() =>
      {
         _store.DeleteRole(RoleId);
         ReloadCore();
      });
   }

   /// <summary>
   /// 判断当前选中角色是否允许删除。
   /// </summary>
   /// <returns>当前选中角色是否允许删除的判断结果。</returns>
   private bool CanDeleteSelectedRole() => IsPersistedRole;

   /// <summary>
   /// 开始录入新角色。
   /// </summary>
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

   /// <summary>
   /// 保存角色基本资料。
   /// </summary>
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

   /// <summary>
   /// 判断当前角色信息是否允许保存。
   /// </summary>
   /// <returns>当前角色信息是否允许保存的判断结果。</returns>
   private bool CanSaveRole() => IsEditorEnabled;

   /// <summary>
   /// 保存角色模块权限。
   /// </summary>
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

   /// <summary>
   /// 判断当前权限修改是否允许保存。
   /// </summary>
   /// <returns>当前权限修改是否允许保存的判断结果。</returns>
   private bool CanSavePermissions() => IsPersistedRole;

   /// <summary>
   /// 重新读取角色及其权限。
   /// </summary>
   [RelayCommand]
   private void Reload() => ReloadCore();

   /// <summary>
   /// 重新加载当前权限管理页面的数据。
   /// </summary>
   /// <param name="selectedRoleId">当前选中的角色标识。</param>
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

   /// <summary>
   /// 加载角色信息。
   /// </summary>
   /// <param name="role">角色信息。</param>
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

   /// <summary>
   /// 加载权限规则集合。
   /// </summary>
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

   /// <summary>
   /// 清除编辑器。
   /// </summary>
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

   /// <summary>
   /// 刷新角色列表并保留未保存的权限勾选。
   /// </summary>
   /// <param name="savedRole">保存完成的角色。</param>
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

   /// <summary>
   /// 执行权限库操作并统一报告错误。
   /// </summary>
   /// <param name="action">流程动作。</param>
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
