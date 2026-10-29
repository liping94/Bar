using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;
using Prism.Mvvm;

namespace BarChip.PermissionControl.ViewModels;

/// <summary>
/// 用户数据库维护和角色关联配置页。
/// </summary>
public partial class UserPermissionManagementViewModel : BindableBase
{
   private readonly IPermissionStore _store;
   private UserAccount? _selectedUser;
   private string _userId = string.Empty;
   private string _userName = string.Empty;
   private string? _displayName;
   private string _password = string.Empty;
   private bool _isEnabled = true;
   private bool _isSuperAdministrator;
   private bool _isEditorEnabled;
   private bool _isPersistedUser;
   private string? _errorMessage;

   /// <summary>
   /// 创建用户角色管理 ViewModel。
   /// </summary>
   /// <param name="store">持久化存储。</param>
   public UserPermissionManagementViewModel(IPermissionStore store)
   {
      _store = store ?? throw new ArgumentNullException(nameof(store));
      ReloadCore();
   }

   /// <summary>
   /// 数据库用户列表。
   /// </summary>
   public ObservableCollection<UserAccount> Users { get; } = new();

   /// <summary>
   /// 当前用户可关联的角色。
   /// </summary>
   public ObservableCollection<RoleAssignmentItemViewModel> RoleAssignments { get; } = new();

   /// <summary>
   /// 当前选择用户。
   /// </summary>
   public UserAccount? SelectedUser
   {
      get => _selectedUser;
      set
      {
         if (!SetProperty(ref _selectedUser, value) || value is null)
            return;

         LoadUser(value);
      }
   }

   /// <summary>
   /// 用户 Id。
   /// </summary>
   public string UserId
   {
      get => _userId;
      private set => SetProperty(ref _userId, value);
   }

   /// <summary>
   /// 唯一登录名。
   /// </summary>
   public string UserName
   {
      get => _userName;
      set => SetProperty(ref _userName, value);
   }

   /// <summary>
   /// 显示名称。
   /// </summary>
   public string? DisplayName
   {
      get => _displayName;
      set => SetProperty(ref _displayName, value);
   }

   /// <summary>
   /// 新用户密码；编辑已有用户时留空表示不修改密码。
   /// </summary>
   public string Password
   {
      get => _password;
      set => SetProperty(ref _password, value);
   }

   /// <summary>
   /// 用户是否启用。
   /// </summary>
   public bool IsEnabled
   {
      get => _isEnabled;
      set => SetProperty(ref _isEnabled, value);
   }

   /// <summary>
   /// 是否为超级管理员。
   /// </summary>
   public bool IsSuperAdministrator
   {
      get => _isSuperAdministrator;
      set => SetProperty(ref _isSuperAdministrator, value);
   }

   /// <summary>
   /// 用户资料编辑区是否启用。
   /// </summary>
   public bool IsEditorEnabled
   {
      get => _isEditorEnabled;
      private set
      {
         if (SetProperty(ref _isEditorEnabled, value))
            SaveUserCommand.NotifyCanExecuteChanged();
      }
   }

   /// <summary>
   /// 当前用户是否已经保存到数据库。
   /// </summary>
   public bool IsPersistedUser
   {
      get => _isPersistedUser;
      private set
      {
         if (SetProperty(ref _isPersistedUser, value))
         {
            SaveRolesCommand.NotifyCanExecuteChanged();
            DeleteSelectedUserCommand.NotifyCanExecuteChanged();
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
   /// 删除当前用户；调用前应由界面确认。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanDeleteSelectedUser))]
   private async Task DeleteSelectedUser()
   {
      if (!IsPersistedUser)
         return;

      var selected = UserId;
      if (!await PermissionConfirmation.ConfirmAsync(BarChip.Language.LangService.Instance.GetValue("UiDeleteThisUserAndAllRoleAssignments")))
         return;

      if (!Equals(selected, UserId)) return;
      ExecuteDatabaseAction(() =>
      {
         _store.DeleteUser(UserId);
         ReloadCore();
      });
   }

   /// <summary>
   /// 判断当前选中用户是否允许删除。
   /// </summary>
   /// <returns>当前选中用户是否允许删除的判断结果。</returns>
   private bool CanDeleteSelectedUser() => IsPersistedUser;

   /// <summary>
   /// 开始录入新用户。
   /// </summary>
   [RelayCommand]
   private void New()
   {
      SelectedUser = null;
      UserId = PermissionKey.NewId();
      UserName = string.Empty;
      DisplayName = null;
      Password = string.Empty;
      IsEnabled = true;
      IsSuperAdministrator = false;
      IsEditorEnabled = true;
      IsPersistedUser = false;
      RoleAssignments.Clear();
      ErrorMessage = null;
   }

   /// <summary>
   /// 保存用户基本资料。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanSaveUser))]
   private void SaveUser()
   {
      var wasPersisted = IsPersistedUser;
      var credential = CreateCredentialForSave(wasPersisted);
      if (credential is null)
         return;

      var user = new UserAccount
      {
         Id = UserId,UserName = UserName,DisplayName = DisplayName,IsEnabled = IsEnabled,
         IsSuperAdministrator = IsSuperAdministrator,Credential = credential
      };
      
      ExecuteDatabaseAction(() =>
      {
         _store.UpsertUser(user);
         Password = string.Empty;
         if (wasPersisted)
            RefreshUserListPreservingRoleSelections(user);
         else
            ReloadCore(user.Id);
      });
   }

   /// <summary>
   /// 判断当前账号信息是否允许保存。
   /// </summary>
   /// <returns>当前账号信息是否允许保存的判断结果。</returns>
   private bool CanSaveUser() => IsEditorEnabled;

   /// <summary>
   /// 在一个事务中保存用户角色关系。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanSaveRoles))]
   private void SaveRoles()
   {
      var roleIds = RoleAssignments
         .Where(item => item.IsAssigned)
         .Select(item => item.Role.Id)
         .ToArray();

      ExecuteDatabaseAction(() =>
      {
         _store.ReplaceUserRoles(UserId, roleIds);
         LoadRoleAssignments();
      });
   }

   /// <summary>
   /// 判断当前用户角色分配是否允许保存。
   /// </summary>
   /// <returns>当前用户角色分配是否允许保存的判断结果。</returns>
   private bool CanSaveRoles() => IsPersistedUser;

   /// <summary>
   /// 重新读取用户及其角色关系。
   /// </summary>
   [RelayCommand]
   private void Reload() => ReloadCore();

   /// <summary>
   /// 重新加载当前权限管理页面的数据。
   /// </summary>
   /// <param name="selectedUserId">当前选中的用户标识。</param>
   private void ReloadCore(string? selectedUserId = null)
   {
      ErrorMessage = null;
      var users = _store.GetUsers();
      Users.Clear();
      foreach (var user in users)
         Users.Add(user);

      var selected = !string.IsNullOrWhiteSpace(selectedUserId)
         ? users.FirstOrDefault(user => PermissionKey.Comparer.Equals(user.Id, selectedUserId))
         : users.FirstOrDefault();

      // 先清空选择，确保刷新同一用户时也会重新读取角色关系。
      SelectedUser = null;
      SelectedUser = selected;
      if (selected is null)
         ClearEditor();
   }

   /// <summary>
   /// 加载用户信息。
   /// </summary>
   /// <param name="user">用户信息。</param>
   private void LoadUser(UserAccount user)
   {
      UserId = user.Id;
      UserName = user.UserName;
      DisplayName = user.DisplayName;
      Password = string.Empty;
      IsEnabled = user.IsEnabled!.Value;
      IsSuperAdministrator = user.IsSuperAdministrator;
      IsEditorEnabled = true;
      IsPersistedUser = true;
      ErrorMessage = null;
      LoadRoleAssignments();
   }

   /// <summary>
   /// 加载用户角色分配。
   /// </summary>
   private void LoadRoleAssignments()
   {
      var assignedRoleIds = _store.GetUserRoleIds(UserId).ToHashSet(PermissionKey.Comparer);
      RoleAssignments.Clear();
      foreach (var role in _store.GetRoles())
      {
         RoleAssignments.Add(new RoleAssignmentItemViewModel(
            role,
            assignedRoleIds.Contains(role.Id)));
      }
   }

   /// <summary>
   /// 清除编辑器。
   /// </summary>
   private void ClearEditor()
   {
      SelectedUser = null;
      UserId = string.Empty;
      UserName = string.Empty;
      DisplayName = null;
      Password = string.Empty;
      IsEnabled = true;
      IsSuperAdministrator = false;
      IsEditorEnabled = false;
      IsPersistedUser = false;
      RoleAssignments.Clear();
   }

   /// <summary>
   /// 刷新用户列表并保留尚未保存的角色选择。
   /// </summary>
   /// <param name="savedUser">保存完成的用户。</param>
   private void RefreshUserListPreservingRoleSelections(UserAccount savedUser)
   {
      var selectedRoleIds = RoleAssignments
         .Where(item => item.IsAssigned)
         .Select(item => item.Role.Id)
         .ToHashSet(PermissionKey.Comparer);
      var users = _store.GetUsers();

      Users.Clear();
      foreach (var user in users)
         Users.Add(user);

      var selected = users.FirstOrDefault(user =>
         PermissionKey.Comparer.Equals(user.Id, savedUser.Id)) ?? savedUser;

      UserId = selected.Id;
      UserName = selected.UserName;
      DisplayName = selected.DisplayName;
      Password = string.Empty;
      IsEnabled = selected.IsEnabled!.Value;
      IsSuperAdministrator = selected.IsSuperAdministrator;
      IsEditorEnabled = true;
      IsPersistedUser = true;

      SelectedUser = null;
      SetProperty(ref _selectedUser, selected, nameof(SelectedUser));

      RoleAssignments.Clear();
      foreach (var role in _store.GetRoles())
      {
         RoleAssignments.Add(new RoleAssignmentItemViewModel(
            role,
            selectedRoleIds.Contains(role.Id)));
      }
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

   /// <summary>
   /// 根据密码输入创建或保留用户凭据。
   /// </summary>
   /// <param name="wasPersisted">是否已完成持久化。</param>
   /// <returns>需要保存的密码凭据；未配置时为 null。</returns>
   private PasswordCredential? CreateCredentialForSave(bool wasPersisted)
   {
      if (!string.IsNullOrWhiteSpace(Password))
         return PasswordCredential.Create(Password);

      if (wasPersisted && SelectedUser?.Credential is not null)
         return SelectedUser.Credential;

      ErrorMessage = BarChip.Language.LangService.Instance.GetValue("UiNewUsersRequireAPasswordExistingUsersWithoutOne");
      return null;
   }
}
