using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Models;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.PermissionControl.ViewModels;

public sealed class AccessChoice : BarChip.Share.Localization.LocalizedBindableBase
{
   private bool _selected;
   /// <summary>
   /// 稳定标识。
   /// </summary>
   public string Id { get; init; } = "";
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; init; } = "";
   /// <summary>
   /// 是否允许编辑。
   /// </summary>
   public bool CanEdit { get; init; } = true;
   /// <summary>
   /// 是否可用。
   /// </summary>
   public bool Available { get; init; } = true;
   /// <summary>
   /// 提示信息。
   /// </summary>
   public string Hint { get; init; } = "";
   /// <summary>
   /// 是否选中。
   /// </summary>
   public bool IsSelected { get => _selected; set => SetProperty(ref _selected, value); }
}

public sealed class AccessGroup : BarChip.Share.Localization.LocalizedBindableBase
{
   private bool _updating;
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; }
   /// <summary>
   /// 可导航页面集合。
   /// </summary>
   public ObservableCollection<AccessChoice> Pages { get; }
   /// <summary>
   /// 是否展开。
   /// </summary>
   public bool IsExpanded { get; set; }
   /// <summary>
   /// 是否只读。
   /// </summary>
   public bool IsReadOnly { get; }
   /// <summary>
   /// 初始化 AccessGroup 实例。
   /// </summary>
   /// <param name="name">名称。</param>
   /// <param name="pages">可导航页面集合。</param>
   /// <param name="readOnly">是否禁止编辑。</param>
   public AccessGroup(string name, IEnumerable<AccessChoice> pages, bool readOnly = false, string? code = null)
   {
      Name = name; Pages = [.. pages]; IsReadOnly = readOnly;
      IsExpanded = code == ApplicationPermissions.Parameters;
      foreach (var page in Pages) page.PropertyChanged += (_, _) => { if (!_updating) Refresh(); };
   }
   /// <summary>
   /// 是否允许编辑。
   /// </summary>
   public bool CanEdit => !IsReadOnly && Pages.Any(p => p.CanEdit);
   /// <summary>
   /// 摘要信息。
   /// </summary>
   [BarChip.Language.LocalizedProperty] public string Summary => BarChip.Language.LangService.Instance.Format("Ui01Available", Pages.Count(p => p.Available && p.IsSelected), Pages.Count(p => p.Available));
   /// <summary>
   /// 是否选中。
   /// </summary>
   public bool? IsSelected
   {
      get => Pages.Any(p => p.Available) && Pages.Where(p => p.Available).All(p => p.IsSelected) ? true : Pages.Any(p => p.Available && p.IsSelected) ? null : false;
      set
      {
         _updating = true;
         foreach (var page in Pages.Where(p => p.CanEdit)) page.IsSelected = value == true;
         _updating = false; Refresh();
      }
   }
   /// <summary>
   /// 刷新界面或缓存中的当前状态。
   /// </summary>
   private void Refresh() { RaisePropertyChanged(nameof(IsSelected)); RaisePropertyChanged(nameof(Summary)); }
}

/// <summary>
/// 提供用户与角色两个编辑页签，并在鉴权后提交事务写入。
/// </summary>
public partial class UsersRolesViewModel : BarChip.Share.Localization.LocalizedBindableBase, IDialogResultable<bool>
{
   private readonly IPermissionStore? _store;
   private bool _loading, _dirty, _newUser, _newRole;
   private int _tab;
   private string _search = "", _name = "", _login = "", _password = "", _roleName = "", _description = "", _message = "";
   private bool _enabled = true, _roleEnabled = true;
   private UserAccount? _user;
   private RoleDefinition? _role;
   /// <summary>
   /// 确认操作的回调。
   /// </summary>
   public Func<string, Task<bool>>? Confirm { get; set; }
   private bool _confirmationPending;
   private int _confirmationVersion;
   private CancellationTokenSource? _confirmationCancellation;
   public bool CanInteract => !_confirmationPending;

   /// <summary>离开视图时取消待确认操作，旧提示不能影响之后的编辑。</summary>
   public void CancelConfirmation()
   {
      _confirmationVersion++;
      _confirmationCancellation?.Cancel();
      HandyControl.Controls.Growl.Clear("PermissionManagement");
   }

   private async Task<bool> AskAsync(string message)
   {
      if (_confirmationPending) return false;
      var version = _confirmationVersion;
      _confirmationPending = true; RaisePropertyChanged(nameof(CanInteract)); SaveCommand.NotifyCanExecuteChanged();
      using var cancellation = new CancellationTokenSource();
      _confirmationCancellation = cancellation;
      try
      {
         var result = await (Confirm?.Invoke(message) ?? PermissionConfirmation.ConfirmAsync(message, "PermissionManagement", cancellation.Token));
         return result && version == _confirmationVersion;
      }
      finally
      {
         _confirmationCancellation = null;
         _confirmationPending = false; RaisePropertyChanged(nameof(CanInteract)); SaveCommand.NotifyCanExecuteChanged();
      }
   }

   /// <summary>选择绑定先恢复旧值，确认后再切换，取消时保留草稿。</summary>
   private async void ChangeSelection(string property, Action apply)
   {
      if (_loading) { apply(); return; }
      if (_confirmationPending) { RestoreSelection(property); return; }
      if (!IsDirty) { apply(); return; }
      RestoreSelection(property);
      try { if (await LeaveDraftAsync()) apply(); }
      catch (Exception ex) { Message = ex.Message; }
   }
   /// <summary>
   /// 初始化 UsersRolesViewModel 实例。
   /// </summary>
   public UsersRolesViewModel()
   {
      if (DesignerProperties.GetIsInDesignMode(new DependencyObject())) return;
      _store = PermissionControlRuntime.ResolveStore(); Initialize();
   }
   /// <summary>
   /// 初始化 UsersRolesViewModel 实例。
   /// </summary>
   /// <param name="store">持久化存储。</param>
   public UsersRolesViewModel(IPermissionStore store) { _store = store; Initialize(); }
   /// <summary>
   /// 初始化当前对象的编辑或运行状态。
   /// </summary>
   private void Initialize()
   {
      Reload();
      if (!PermissionSession.Current.CanAccess(ApplicationPermissions.Users)) _tab = 1;
      WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
   }
   /// <summary>
   /// 用户集合。
   /// </summary>
   public ObservableCollection<UserAccount> Users { get; } = [];
   /// <summary>
   /// 角色集合。
   /// </summary>
   public ObservableCollection<RoleDefinition> Roles { get; } = [];
   /// <summary>
   /// 可分配的角色选项。
   /// </summary>
   public ObservableCollection<AccessChoice> RoleChoices { get; } = [];
   /// <summary>
   /// 用户的权限预览。
   /// </summary>
   public ObservableCollection<AccessGroup> UserAccess { get; } = [];
   /// <summary>
   /// 角色的权限配置。
   /// </summary>
   public ObservableCollection<AccessGroup> RoleAccess { get; } = [];
   /// <summary>
   /// 筛选后的用户集合。
   /// </summary>
   public IEnumerable<UserAccount> FilteredUsers => Users.Where(u => (u.EffectiveDisplayName + " " + u.UserName).Contains(Search, StringComparison.OrdinalIgnoreCase));
   /// <summary>
   /// 搜索文本。
   /// </summary>
   public string Search { get => _search; set { if (SetProperty(ref _search, value)) RaisePropertyChanged(nameof(FilteredUsers)); } }
   /// <summary>
   /// 当前选中的页签。
   /// </summary>
   public int SelectedTab { get => _tab; set { if (_tab == value) return; ChangeSelection(nameof(SelectedTab), () => { SetProperty(ref _tab, value, nameof(SelectedTab)); Reload(); }); } }
   /// <summary>
   /// 当前选中的用户信息。
   /// </summary>
   public UserAccount? SelectedUser { get => _user; set { if (ReferenceEquals(_user, value)) return; ChangeSelection(nameof(SelectedUser), () => { SetProperty(ref _user, value, nameof(SelectedUser)); LoadUser(); }); } }
   /// <summary>
   /// 当前选中的角色信息。
   /// </summary>
   public RoleDefinition? SelectedRole { get => _role; set { if (ReferenceEquals(_role, value)) return; ChangeSelection(nameof(SelectedRole), () => { SetProperty(ref _role, value, nameof(SelectedRole)); LoadRole(); }); } }
   /// <summary>
   /// 恢复当前选择。
   /// </summary>
   /// <param name="property">属性元数据。</param>
   private void RestoreSelection(string property) => Application.Current?.Dispatcher.BeginInvoke(new Action(() => RaisePropertyChanged(property)));
   /// <summary>
   /// 显示名称。
   /// </summary>
   public string DisplayName { get => _name; set { if (SetProperty(ref _name, value)) Mark(); } }
   /// <summary>
   /// 登录账号。
   /// </summary>
   public string LoginName { get => _login; set { if (SetProperty(ref _login, value)) Mark(); } }
   /// <summary>
   /// 密码。
   /// </summary>
   public string Password { get => _password; set { if (SetProperty(ref _password, value)) Mark(); } }
   /// <summary>
   /// 角色名称。
   /// </summary>
   public string RoleName { get => _roleName; set { if (SetProperty(ref _roleName, value)) Mark(); } }
   /// <summary>
   /// 描述信息。
   /// </summary>
   public string Description { get => _description; set { if (SetProperty(ref _description, value)) Mark(); } }
   /// <summary>
   /// 用户是否启用。
   /// </summary>
   public bool UserEnabled { get => _enabled; set { if (SetProperty(ref _enabled, value)) { Mark(); PreviewUser(); } } }
   /// <summary>
   /// 角色是否启用。
   /// </summary>
   public bool RoleEnabled { get => _roleEnabled; set { if (SetProperty(ref _roleEnabled, value)) Mark(); } }
   /// <summary>
   /// 是否允许修改用户启用状态。
   /// </summary>
   public bool CanChangeUserStatus => _user?.IsSuperAdministrator != true;
   /// <summary>
   /// 是否为超级管理员。
   /// </summary>
   public bool IsSuperAdministrator => _user?.IsSuperAdministrator == true;
   /// <summary>
   /// 是否选中用户。
   /// </summary>
   public bool HasUser => _user is not null;
   /// <summary>
   /// 是否选中角色。
   /// </summary>
   public bool HasRole => _role is not null;
   /// <summary>
   /// 是否正在创建用户。
   /// </summary>
   public bool IsNewUser => _newUser;
   /// <summary>
   /// 是否存在未保存的修改。
   /// </summary>
   public bool IsDirty { get => _dirty; private set { SetProperty(ref _dirty, value); RaisePropertyChanged(nameof(Status)); SaveCommand.NotifyCanExecuteChanged(); } }
   /// <summary>
   /// 状态说明。
   /// </summary>
   [BarChip.Language.LocalizedProperty] public string Status => IsDirty ? BarChip.Language.LangService.Instance.GetValue("UiUnsavedChanges") : BarChip.Language.LangService.Instance.GetValue("UiAllChangesSaved");
   /// <summary>
   /// 提示或日志消息。
   /// </summary>
   public string Message { get => _message; private set => SetProperty(ref _message, value); }
   /// <summary>
   /// 操作结果。
   /// </summary>
   public bool Result { get; set; }
   /// <summary>
   /// 关闭窗口的回调。
   /// </summary>
   public Action? CloseAction { get; set; }
   /// <summary>
   /// 标记当前编辑状态。
   /// </summary>
   private void Mark() { if (!_loading) { IsDirty = true; Message = ""; } }
   /// <summary>
   /// 处理离开当前用户或角色编辑前的草稿。
   /// </summary>
   /// <returns>处理离开当前用户或角色编辑前的草稿是否成功。</returns>
   private async Task<bool> LeaveDraftAsync() => CanInteract && (!IsDirty || await AskAsync(BarChip.Language.LangService.Instance.GetValue("UiThereAreUnsavedChangesDiscardThem")));
   /// <summary>
   /// 当前操作所需的权限编码。
   /// </summary>
   private string RequiredCode => SelectedTab == 0 ? ApplicationPermissions.Users : ApplicationPermissions.Roles;
   /// <summary>
   /// 在权限变化后刷新可见内容和命令状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void AccessChanged(object? sender, EventArgs e)
   {
      CancelConfirmation();
      SaveCommand.NotifyCanExecuteChanged();
      if (!PermissionSession.Current.CanAccess(RequiredCode))
      {
         _loading = true; Password = ""; IsDirty = false;
         if (PermissionSession.Current.CanAccess(ApplicationPermissions.Users)) SelectedTab = 0;
         else if (PermissionSession.Current.CanAccess(ApplicationPermissions.Roles)) SelectedTab = 1;
         else CloseAction?.Invoke();
         _loading = false;
      }
   }
   /// <summary>
   /// 重新加载数据并刷新编辑状态。
   /// </summary>
   private void Reload()
   {
      if (_store is null) return;
      var userId = _user?.Id; var roleId = _role?.Id;
      _loading = true;
      Users.Clear(); foreach (var user in _store.GetUsers()) Users.Add(user);
      Roles.Clear(); foreach (var role in _store.GetRoles()) Roles.Add(role);
      _newUser = _newRole = false;
      _user = Users.FirstOrDefault(u => u.Id == userId) ?? Users.FirstOrDefault();
      _role = Roles.FirstOrDefault(r => r.Id == roleId) ?? Roles.FirstOrDefault();
      RaisePropertyChanged(nameof(SelectedUser)); RaisePropertyChanged(nameof(SelectedRole)); RaisePropertyChanged(nameof(FilteredUsers));
      LoadUser(); LoadRole(); _loading = false; IsDirty = false;
   }
   /// <summary>
   /// 加载用户信息。
   /// </summary>
   private void LoadUser()
   {
      if (_store is null) return;
      var loading = _loading; _loading = true;
      _newUser = _user is not null && Users.All(u => u.Id != _user.Id);
      DisplayName = _user?.DisplayName ?? ""; LoginName = _user?.UserName ?? ""; Password = ""; UserEnabled = _user?.IsEnabled != false;
      RoleChoices.Clear();
      var assigned = _user is not null && !_newUser ? _store.GetUserRoleIds(_user.Id!) : [];
      foreach (var role in Roles)
      {
         var choice = new AccessChoice { Id = role.Id, Name = role.Name + (role.IsEnabled ? "" : BarChip.Language.LangService.Instance.GetValue("UiDisabled")), IsSelected = assigned.Contains(role.Id), CanEdit = !IsSuperAdministrator };
         choice.PropertyChanged += (_, _) => { Mark(); PreviewUser(); };
         RoleChoices.Add(choice);
      }
      foreach (var p in new[] { nameof(HasUser), nameof(IsNewUser), nameof(IsSuperAdministrator), nameof(CanChangeUserStatus) }) RaisePropertyChanged(p);
      PreviewUser(); _loading = loading; IsDirty = false; Message = "";
   }
   /// <summary>
   /// 计算并显示所选用户的实际权限。
   /// </summary>
   private void PreviewUser()
   {
      if (_store is null || _user is null) return;
      var data = _store.LoadDataSet();
      var preview = new UserAccount { Id = "preview", UserName = "preview", DisplayName = "preview", IsEnabled = UserEnabled, IsSuperAdministrator = IsSuperAdministrator };
      using var service = new PermissionService(new(data.Modules, [preview], data.Roles,
         RoleChoices.Where(c => c.IsSelected).Select(c => new UserRoleAssignment(preview.Id, c.Id)), data.PermissionRules.Where(r => r.SubjectType == PermissionSubjectType.Role)));
      UserAccess.Clear();
      foreach (var group in ApplicationPermissions.Groups)
         UserAccess.Add(new(group.Name, group.Pages.Select(p => new AccessChoice { Id = p.Code, Name = p.Name, Available = p.Available, CanEdit = false, IsSelected = p.Available && service.HasPermission(preview.Id, p.Code), Hint = p.Available ? BarChip.Language.LangService.Instance.GetValue("UiCheckedItemsAreAllowed") : BarChip.Language.LangService.Instance.GetValue("UiNotAvailableYet") }), true, group.Code));
   }
   /// <summary>
   /// 为角色编辑草稿建立权限预览服务。
   /// </summary>
   /// <param name="retainedOnly">是否仅包含仍然保留的记录。</param>
   /// <returns>基于编辑草稿建立的权限判定服务。</returns>
   private PermissionService RoleService(bool retainedOnly)
   {
      var data = _store!.LoadDataSet();
      // Drafts may be unnamed; only the permission preview needs a valid snapshot name.
      // Keep the editable name empty so SaveRole still enforces the required field.
      var role = _role! with
      {
         Name = string.IsNullOrWhiteSpace(_role.Name) ? "preview" : _role.Name,
         IsEnabled = true
      };
      var leafIds = data.Modules.Where(m => ApplicationPermissions.Pages.Any(p => p.Code == m.Code)).Select(m => m.Id).ToHashSet();
      return new(new(data.Modules, [new UserAccount { Id = "preview", UserName = "preview" }], [role],
         [new UserRoleAssignment("preview", role.Id)], data.PermissionRules.Where(r => r.SubjectType == PermissionSubjectType.Role && r.SubjectId == role.Id && (!retainedOnly || !leafIds.Contains(r.ModuleId)))));
   }
   /// <summary>
   /// 加载角色信息。
   /// </summary>
   private void LoadRole()
   {
      if (_store is null) return;
      var loading = _loading; _loading = true;
      _newRole = _role is not null && Roles.All(r => r.Id != _role.Id);
      RoleName = _role?.Name ?? ""; Description = _role?.Description ?? ""; RoleEnabled = _role?.IsEnabled != false;
      RoleAccess.Clear();
      if (_role is not null)
      {
         using var service = RoleService(false); using var inherited = RoleService(true);
         foreach (var group in ApplicationPermissions.Groups)
         {
            var choices = group.Pages.Select(p =>
            {
               var result = inherited.Authorize("preview", p.Code);
               var editable = p.Available && result.Reason is not (AuthorizationReason.ExplicitlyDenied or AuthorizationReason.ModuleDisabled or AuthorizationReason.ModuleNotFound);
               var choice = new AccessChoice { Id = p.Code, Name = p.Name, Available = p.Available, CanEdit = editable, IsSelected = p.Available && service.HasPermission("preview", p.Code),
                  Hint = !p.Available ? BarChip.Language.LangService.Instance.GetValue("UiNotAvailableYet") : !editable ? BarChip.Language.LangService.Instance.GetValue("UiThisModuleIsDisabledOrExplicitlyDeniedByA") : BarChip.Language.LangService.Instance.GetValue("UiSelectTabsAvailableToThisRole") };
               choice.PropertyChanged += (_, _) => Mark(); return choice;
            });
            RoleAccess.Add(new(group.Name, choices, code: group.Code));
         }
      }
      RaisePropertyChanged(nameof(HasRole)); _loading = loading; IsDirty = false; Message = "";
   }
   /// <summary>
   /// 创建新的用户编辑草稿。
   /// </summary>
   [RelayCommand] private async Task NewUser()
   {
      if (!PermissionSession.Current.CanAccess(ApplicationPermissions.Users) || !await LeaveDraftAsync()) return;
      _loading = true; SelectedUser = new UserAccount { Id = Guid.NewGuid().ToString("N"), UserName = "" }; _loading = false; IsDirty = true;
   }
   /// <summary>
   /// 创建新的角色编辑草稿。
   /// </summary>
   [RelayCommand] private async Task NewRole()
   {
      if (!PermissionSession.Current.CanAccess(ApplicationPermissions.Roles) || !await LeaveDraftAsync()) return;
      _loading = true; SelectedRole = new RoleDefinition(Guid.NewGuid().ToString("N"), ""); _loading = false; IsDirty = true;
   }
   /// <summary>
   /// 判断当前编辑内容是否允许保存。
   /// </summary>
   /// <returns>当前编辑内容是否允许保存的判断结果。</returns>
   private bool CanSave() => CanInteract && IsDirty && PermissionSession.Current.CanAccess(RequiredCode);
   /// <summary>
   /// 保存当前编辑内容。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanSave))] private async Task Save()
   {
      try
      {
         if (!CanInteract) return;
         PermissionSession.Current.Demand(RequiredCode);
         if (SelectedTab == 0) SaveUser(); else if (!await SaveRole()) return;
         Reload(); Message = BarChip.Language.LangService.Instance.GetValue("UiSavedPermissionsAreNowActive");
      }
      catch (Exception e) { Message = e.GetBaseException().Message; }
   }
   /// <summary>
   /// 保存用户信息。
   /// </summary>
   private void SaveUser()
   {
      if (_user is null) throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiSelectAUser"));
      if (string.IsNullOrWhiteSpace(DisplayName) || string.IsNullOrWhiteSpace(LoginName)) throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiEnterADisplayNameAndLoginAccount"));
      if (!IsSuperAdministrator && !RoleChoices.Any(c => c.IsSelected)) throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiSelectAtLeastOneRole"));
      var latest = _store!.GetUsers().FirstOrDefault(u => u.Id == _user.Id);
      if (!_newUser && latest is null) throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiThisUserWasDeletedReloadToContinue"));
      if (latest?.IsSuperAdministrator != _user.IsSuperAdministrator && !_newUser) throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiAccountIdentityChangedReloadToContinue"));
      var credential = string.IsNullOrEmpty(Password) ? latest?.Credential : PasswordCredential.Create(Password);
      if (credential is null) throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiSetAnInitialPassword"));
      var user = new UserAccount { Id = _user.Id, UserName = LoginName.Trim(), DisplayName = DisplayName.Trim(), IsEnabled = IsSuperAdministrator || UserEnabled,
         IsSuperAdministrator = IsSuperAdministrator, Credential = credential };
      _store.SaveUserWithRoles(user, RoleChoices.Where(c => c.IsSelected).Select(c => c.Id));
   }
   /// <summary>
   /// 保存角色信息。
   /// </summary>
   /// <returns>保存角色信息是否成功。</returns>
   private async Task<bool> SaveRole()
   {
      if (_role is null || string.IsNullOrWhiteSpace(RoleName)) throw new InvalidOperationException(BarChip.Language.LangService.Instance.GetValue("UiEnterARoleName"));
      var modules = _store!.GetModules().ToDictionary(m => m.Code, StringComparer.OrdinalIgnoreCase);
      var leaves = ApplicationPermissions.Pages.Select(p => modules.GetValueOrDefault(p.Code)?.Id).Where(id => id is not null).ToHashSet();
      var old = _store.GetPermissionRules(PermissionSubjectType.Role, _role.Id);
      var rules = old.Where(r => !leaves.Contains(r.ModuleId)).ToList();
      using var inherited = RoleService(true);
      foreach (var choice in RoleAccess.SelectMany(g => g.Pages))
      {
         if (!modules.TryGetValue(choice.Id, out var module)) continue;
         if (choice.IsSelected) rules.Add(new(PermissionSubjectType.Role, _role.Id, module.Id, PermissionEffect.Allow));
         else if (old.Any(r => r.ModuleId == module.Id && r.Effect == PermissionEffect.Deny) || inherited.HasPermission("preview", choice.Id))
            rules.Add(new(PermissionSubjectType.Role, _role.Id, module.Id, PermissionEffect.Deny));
      }
      if (!_newRole && _store.GetUsers().Any(u => _store.GetUserRoleIds(u.Id!).Contains(_role.Id)) && !await AskAsync(BarChip.Language.LangService.Instance.GetValue("UiSavingUpdatesTabAccessImmediatelyForUsersWithThis"))) return false;
      PermissionSession.Current.Demand(ApplicationPermissions.Roles);
      _store.SaveRoleWithPermissions(_role with { Name = RoleName.Trim(), Description = Description.Trim(), IsEnabled = RoleEnabled }, rules);
      return true;
   }
   /// <summary>
   /// 发起放弃当前草稿的操作。
   /// </summary>
   [RelayCommand] private void Discard() { if (CanInteract) Reload(); }
   /// <summary>
   /// 删除用户信息。
   /// </summary>
   [RelayCommand] private async Task DeleteUser()
   {
      try
      {
         if (!CanInteract) return;
         PermissionSession.Current.Demand(ApplicationPermissions.Users);
         if (_user is null || _newUser || IsSuperAdministrator) return;
         if (await AskAsync(BarChip.Language.LangService.Instance.Format("UiDeleteUser0AndTheirRoleAssignments", _user.EffectiveDisplayName))) { PermissionSession.Current.Demand(ApplicationPermissions.Users); _store!.DeleteUser(_user.Id!); Reload(); }
      }
      catch (Exception e) { Message = e.Message; }
   }
   /// <summary>
   /// 删除角色信息。
   /// </summary>
   [RelayCommand] private async Task DeleteRole()
   {
      try
      {
         if (!CanInteract) return;
         PermissionSession.Current.Demand(ApplicationPermissions.Roles);
         if (_role is null || _newRole) return;
         if (await AskAsync(BarChip.Language.LangService.Instance.Format("UiDeleteRole0RemoveItsUserAssignmentsFirstIf", _role.Name))) { PermissionSession.Current.Demand(ApplicationPermissions.Roles); _store!.DeleteRole(_role.Id); Reload(); }
      }
      catch (Exception e) { Message = e.Message; }
   }
   /// <summary>
   /// 确认草稿处理结果后清空密码并关闭编辑窗口。
   /// </summary>
   [RelayCommand] private async Task Close() { if (await LeaveDraftAsync()) { _loading = true; Password = ""; _loading = false; CloseAction?.Invoke(); } }
}
