using System.Collections.ObjectModel;
using System.Windows.Threading;
using BarChip.PermissionControl;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Models;
using BarChip.View.Enums;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

/// <summary>
/// 使用与登录页一致的认证服务和密码凭据存储。
/// </summary>
/// <param name="store">持久化存储。</param>
/// <param name="authentication">账号认证服务。</param>
public partial class AccountDialogViewModel(IPermissionStore store, IPermissionAuthenticationService authentication) : BarChip.Share.Localization.LocalizedBindableBase, IDialogResultable<bool>
{
    private UserAccount? _session;
    private Dispatcher? _dispatcher;
    private bool _listening, _refreshPending, _refreshingUsers;
    /// <summary>
    /// 用户集合。
    /// </summary>
    public ObservableCollection<AccountOption> Users { get; } = new();
    /// <summary>
    /// 是否处于切换账号模式。
    /// </summary>
    public bool IsSwitch { get; private set; }
    /// <summary>
    /// 标题。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Title => IsSwitch ? BarChip.Language.LangService.Instance.GetValue("UiSwitchUser") : BarChip.Language.LangService.Instance.GetValue("UiChangePassword");
    /// <summary>
    /// 提交按钮文字。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string SubmitText => IsBusy ? (IsSwitch ? BarChip.Language.LangService.Instance.GetValue("UiVerifying") : BarChip.Language.LangService.Instance.GetValue("UiSaving")) : (IsSwitch ? BarChip.Language.LangService.Instance.GetValue("UiVerifyAndSwitch") : BarChip.Language.LangService.Instance.GetValue("UiSaveNewPassword"));
    /// <summary>
    /// 密码标签。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string PasswordLabel => IsSwitch ? BarChip.Language.LangService.Instance.GetValue("UiLoginPassword") : BarChip.Language.LangService.Instance.GetValue("UiCurrentPassword");
    /// <summary>
    /// 密码框提示文字。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string PasswordPlaceholder => IsSwitch ? BarChip.Language.LangService.Instance.GetValue("UiEnterTheSelectedAccountSPassword") : BarChip.Language.LangService.Instance.GetValue("UiEnterCurrentPassword");
    /// <summary>
    /// 当前名称。
    /// </summary>
    public string CurrentName { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 当前指标元数据。
    /// </summary>
    public string CurrentMeta { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 当前选中的用户信息。
    /// </summary>
    public AccountOption? SelectedUser
    {
        get;
        set
        {
            // Ignore the ComboBox's temporary null selection while replacing its items.
            if (_refreshingUsers) return;
            var previous = field;
            if (!SetProperty(ref field, value)) return;
            if (previous?.User.Id != value?.User.Id || previous?.User.UserName != value?.User.UserName)
            { Password = ""; PasswordError = ""; ErrorMessage = ""; }
            RaisePropertyChanged(nameof(SelectedRole)); SubmitCommand.NotifyCanExecuteChanged();
        }
    }
    /// <summary>
    /// 当前选中的角色信息。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string SelectedRole => SelectedUser?.RoleText ?? BarChip.Language.LangService.Instance.GetValue("UiNoOtherEnabledAccountsAvailable");
    /// <summary>
    /// 密码。
    /// </summary>
    public string Password
    {
        get;
        set { if (SetProperty(ref field, value)) { PasswordError = ""; NotifyRules(); } }
    } = "";
    /// <summary>
    /// 新密码输入。
    /// </summary>
    public string NewPassword
    {
        get;
        set { if (SetProperty(ref field, value)) { NewPasswordError = ""; ConfirmPasswordError = ""; NotifyRules(); } }
    } = "";
    /// <summary>
    /// 再次输入的密码。
    /// </summary>
    public string ConfirmPassword
    {
        get;
        set { if (SetProperty(ref field, value)) ConfirmPasswordError = ""; }
    } = "";
    /// <summary>
    /// 与凭据创建规则一致：至少包含一个非空白字符，不裁剪用户输入。
    /// </summary>
    public bool HasValidPassword => !string.IsNullOrWhiteSpace(NewPassword);
    /// <summary>
    /// 密码错误信息。
    /// </summary>
    public string PasswordError { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 新密码验证错误。
    /// </summary>
    public string NewPasswordError { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 确认密码的验证错误。
    /// </summary>
    public string ConfirmPasswordError { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 错误说明。
    /// </summary>
    public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
    /// <summary>
    /// 是否正在执行操作。
    /// </summary>
    public bool IsBusy
    {
        get;
        private set
        {
            if (!SetProperty(ref field, value)) return;
            RaisePropertyChanged(nameof(CanEdit)); RaisePropertyChanged(nameof(SubmitText));
            SubmitCommand.NotifyCanExecuteChanged(); CloseCommand.NotifyCanExecuteChanged();
        }
    }
    /// <summary>
    /// 是否允许编辑。
    /// </summary>
    public bool CanEdit => !IsBusy && !IsSuccess;
    /// <summary>
    /// 操作是否成功。
    /// </summary>
    public bool IsSuccess
    {
        get;
        private set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(CanEdit)); RaisePropertyChanged(nameof(ShowSuccessPanel)); SubmitCommand.NotifyCanExecuteChanged(); } }
    }
    /// <summary>
    /// 是否显示操作成功面板。
    /// </summary>
    public bool ShowSuccessPanel => IsSuccess && !IsSwitch;
    /// <summary>
    /// 成功提示标题。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string SuccessTitle => IsSwitch ? BarChip.Language.LangService.Instance.GetValue("UiUserSwitched") : BarChip.Language.LangService.Instance.GetValue("UiPasswordChanged");
    /// <summary>
    /// 操作结果。
    /// </summary>
    public bool Result { get; set; }
    /// <summary>
    /// 关闭窗口的回调。
    /// </summary>
    public Action? CloseAction { get; set; }
    public event Action<string>? FocusRequested;

    /// <summary>
    /// 初始化当前对象的编辑或运行状态。
    /// </summary>
    /// <param name="operation">运行配置。</param>
    public void Initialize(UserOperation operation)
    {
        IsSwitch = operation == UserOperation.ChangeAccount;
        _session = AccountInfo.Instance.User;
        ClearSensitiveData(); IsSuccess = false; Result = false; ErrorMessage = "";
        _refreshPending = false;
        SelectedUser = null;
        Users.Clear();
        ReloadUsers();
        foreach (var name in new[] { nameof(IsSwitch), nameof(Title), nameof(SubmitText), nameof(PasswordLabel), nameof(PasswordPlaceholder), nameof(SelectedRole), nameof(SuccessTitle), nameof(ShowSuccessPanel) })
            RaisePropertyChanged(name);
        SubmitCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// 启用页面所需的数据观察。
    /// </summary>
    public void Activate()
    {
        if (_listening) return;
        _dispatcher = Dispatcher.CurrentDispatcher;
        _listening = true;
        store.DataChanged += OnStoreChanged;
        RefreshUsersWhenAvailable();
    }

    /// <summary>
    /// 停止页面的数据观察并清理敏感输入。
    /// </summary>
    public void Deactivate()
    {
        _listening = false;
        _refreshPending = false;
        store.DataChanged -= OnStoreChanged;
    }

    /// <summary>
    /// 在持久化存储变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnStoreChanged(object? sender, EventArgs e)
    {
        if (_dispatcher is { } dispatcher && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(new Action(RefreshUsersWhenAvailable));
        else RefreshUsersWhenAvailable();
    }

    /// <summary>
    /// 在用户列表可访问时刷新账号选项。
    /// </summary>
    private void RefreshUsersWhenAvailable()
    {
        if (!_listening || !IsSwitch || IsSuccess) return;
        _refreshPending = true;
        if (IsBusy) return;
        _refreshPending = false;
        ReloadUsers();
    }

    /// <summary>
    /// 重新加载用户集合。
    /// </summary>
    private void ReloadUsers()
    {
        try
        {
            var selectedId = SelectedUser?.User.Id;
            var users = store.GetUsers().Where(u => u.IsEnabled == true && u.Id != _session?.Id)
                .Select(user => new AccountOption(user, RoleText(user))).ToArray();
            SetIdentity(_session);
            _refreshingUsers = true;
            try
            {
                Users.Clear();
                foreach (var user in users) Users.Add(user);
            }
            finally { _refreshingUsers = false; }
            SelectedUser = Users.FirstOrDefault(u => u.User.Id == selectedId) ?? Users.FirstOrDefault();
            RaisePropertyChanged(nameof(SelectedRole));
            if (_session is null) ErrorMessage = BarChip.Language.LangService.Instance.GetValue("UiYourSessionHasExpiredSignInAgain");
        }
        catch { ErrorMessage = BarChip.Language.LangService.Instance.GetValue("UiCannotReadAccountDetailsCloseTheDialogAndTry"); }
        SubmitCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// 生成用户角色的显示文本。
    /// </summary>
    /// <param name="user">用户信息。</param>
    /// <returns>用户所分配角色的显示文本。</returns>
    private string RoleText(UserAccount user)
    {
        if (user.IsSuperAdministrator) return BarChip.Language.LangService.Instance.GetValue("UiSuperAdministrator");
        var ids = store.GetUserRoleIds(user.Id!);
        var roles = store.GetRoles().Where(r => r.IsEnabled && ids.Contains(r.Id)).Select(r => r.Name).ToArray();
        return roles.Length > 0 ? string.Join("、", roles) : BarChip.Language.LangService.Instance.GetValue("UiNoRolesAssigned");
    }

    /// <summary>
    /// 设置身份信息。
    /// </summary>
    /// <param name="user">用户信息。</param>
    private void SetIdentity(UserAccount? user)
    {
        CurrentName = user?.EffectiveDisplayName ?? BarChip.Language.LangService.Instance.GetValue("UiNotSignedIn");
        CurrentMeta = user is null ? "" : $"{user.UserName} · {RoleText(user)}";
    }

    /// <summary>
    /// 通知更新配置规则。
    /// </summary>
    private void NotifyRules()
    {
        RaisePropertyChanged(nameof(HasValidPassword));
    }

    /// <summary>
    /// 清除密码等敏感输入。
    /// </summary>
    public void ClearSensitiveData() { Password = ""; NewPassword = ""; ConfirmPassword = ""; }
    /// <summary>
    /// 判断当前输入是否允许提交。
    /// </summary>
    /// <returns>当前输入是否允许提交的判断结果。</returns>
    private bool CanSubmit() => CanEdit && _session is not null && (!IsSwitch || SelectedUser is not null);
    /// <summary>
    /// 判断当前状态是否允许关闭。
    /// </summary>
    /// <returns>当前状态是否允许关闭的判断结果。</returns>
    private bool CanClose() => !IsBusy;
    /// <summary>
    /// 清空敏感输入并关闭账号对话框。
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanClose))]
    private void Close() { ClearSensitiveData(); CloseAction?.Invoke(); }

    /// <summary>
    /// 校验账号输入并提交当前账号操作。
    /// </summary>
    /// <returns>表示异步操作完成的任务。</returns>
    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        if (!CanSubmit()) return;
        ErrorMessage = "";
        PasswordError = string.IsNullOrWhiteSpace(Password) ? (IsSwitch ? BarChip.Language.LangService.Instance.GetValue("UiEnterTheSelectedAccountSLoginPassword") : BarChip.Language.LangService.Instance.GetValue("UiEnterTheCurrentPassword")) : "";
        if (!IsSwitch)
        {
            NewPasswordError = !HasValidPassword ? BarChip.Language.LangService.Instance.GetValue("UiNewPasswordMustContainAtLeastOneNonWhitespace") : "";
            ConfirmPasswordError = ConfirmPassword.Length == 0 ? BarChip.Language.LangService.Instance.GetValue("UiEnterTheNewPasswordAgain") : ConfirmPassword != NewPassword ? BarChip.Language.LangService.Instance.GetValue("UiNewPasswordsDoNotMatch") : "";
        }
        var invalid = PasswordError.Length > 0 ? "PasswordInput" : NewPasswordError.Length > 0 ? "NewPasswordInput" : ConfirmPasswordError.Length > 0 ? "ConfirmPasswordInput" : null;
        if (invalid is not null) { FocusRequested?.Invoke(invalid); return; }

        IsBusy = true;
        try
        {
            var target = IsSwitch ? SelectedUser!.User : _session!;
            var password = Password;
            var result = await Task.Run(() => authentication.Authenticate(target.UserName!, password));
            if (!result.IsAuthenticated || result.User is null || result.User.Id != target.Id)
            {
                PasswordError = result.ErrorMessage switch
                {
                    "LvAccountUnUse" => BarChip.Language.LangService.Instance.GetValue("UiThisAccountIsDisabledContactAnAdministrator"),
                    "LvNoAccount" => BarChip.Language.LangService.Instance.GetValue("UiThisAccountWasDeletedSelectAnotherAccount"),
                    "LvPwdNotSet" => BarChip.Language.LangService.Instance.GetValue("UiNoPasswordIsSetForThisAccountContactAn"),
                    _ => IsSwitch ? BarChip.Language.LangService.Instance.GetValue("UiIncorrectPasswordEnterTheSelectedAccountSPasswordAgain") : BarChip.Language.LangService.Instance.GetValue("UiIncorrectCurrentPasswordTryAgain")
                };
                FocusRequested?.Invoke("PasswordInput"); return;
            }
            if (AccountInfo.Instance.User?.Id != _session?.Id)
            { ErrorMessage = BarChip.Language.LangService.Instance.GetValue("UiYourIdentityHasChangedCloseTheDialogAndTry"); return; }

            var user = result.User;
            // Resolve the display data before committing so a read error cannot mask a successful save.
            var roleText = RoleText(user);
            if (!IsSwitch)
            {
                var newPassword = NewPassword;
                var credential = await Task.Run(() => PasswordCredential.Create(newPassword));
                // Use a new instance; a failed save must not mutate the authenticated session.
                user = new UserAccount { Id = user.Id, UserName = user.UserName, DisplayName = user.DisplayName,
                    IsEnabled = user.IsEnabled, IsSuperAdministrator = user.IsSuperAdministrator, Credential = credential };
                await Task.Run(() => store.UpsertUser(user));
            }
            AccountInfo.Instance.User = user;
            CurrentName = user.EffectiveDisplayName; CurrentMeta = $"{user.UserName} · {roleText}";
            ClearSensitiveData(); Result = true; IsSuccess = true;
            if (!IsSwitch) FocusRequested?.Invoke("SuccessClose");
        }
        catch { ErrorMessage = IsSwitch ? BarChip.Language.LangService.Instance.GetValue("UiCannotVerifyAccountTryAgainLater") : BarChip.Language.LangService.Instance.GetValue("UiCouldNotSaveThePasswordTryAgainContactAn"); }
        finally
        {
            IsBusy = false;
            if (_refreshPending) RefreshUsersWhenAvailable();
        }
        if (IsSwitch && Result) CloseAction?.Invoke();
    }
}

/// <summary>
/// 账号选择项及其角色说明。
/// </summary>
/// <param name="User">用户信息。</param>
/// <param name="RoleText">角色信息文本。</param>
public sealed record AccountOption(UserAccount User, string RoleText)
{
    /// <summary>
    /// 显示标签。
    /// </summary>
    public string Label => $"{User.EffectiveDisplayName}（{User.UserName}）";
}
