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
public partial class AccountDialogViewModel(IPermissionStore store, IPermissionAuthenticationService authentication) : BindableBase, IDialogResultable<bool>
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
    public string Title => IsSwitch ? "切换用户" : "修改密码";
    /// <summary>
    /// 提交按钮文字。
    /// </summary>
    public string SubmitText => IsBusy ? (IsSwitch ? "正在验证…" : "正在保存…") : (IsSwitch ? "验证并切换" : "保存新密码");
    /// <summary>
    /// 密码标签。
    /// </summary>
    public string PasswordLabel => IsSwitch ? "登录密码" : "原密码";
    /// <summary>
    /// 密码框提示文字。
    /// </summary>
    public string PasswordPlaceholder => IsSwitch ? "请输入所选账号的密码" : "请输入当前密码";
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
    public string SelectedRole => SelectedUser?.RoleText ?? "没有可切换的其他启用账号";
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
    /// 密码长度是否符合要求。
    /// </summary>
    public bool HasLength => NewPassword.Length is >= 8 and <= 32;
    /// <summary>
    /// 密码是否同时包含字母和数字。
    /// </summary>
    public bool HasLettersAndDigits => NewPassword.Any(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z') && NewPassword.Any(c => c is >= '0' and <= '9');
    /// <summary>
    /// 当前值是否与原值不同。
    /// </summary>
    public bool IsDifferent => Password.Length > 0 && NewPassword.Length > 0 && Password != NewPassword;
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
    public string SuccessTitle => IsSwitch ? "用户已切换" : "密码修改成功";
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
            if (_session is null) ErrorMessage = "当前登录信息已失效，请重新登录。";
        }
        catch { ErrorMessage = "无法读取账号信息，请关闭弹窗后重试。"; }
        SubmitCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// 生成用户角色的显示文本。
    /// </summary>
    /// <param name="user">用户信息。</param>
    /// <returns>用户所分配角色的显示文本。</returns>
    private string RoleText(UserAccount user)
    {
        if (user.IsSuperAdministrator) return "超级管理员";
        var ids = store.GetUserRoleIds(user.Id!);
        var roles = store.GetRoles().Where(r => r.IsEnabled && ids.Contains(r.Id)).Select(r => r.Name).ToArray();
        return roles.Length > 0 ? string.Join("、", roles) : "未分配角色";
    }

    /// <summary>
    /// 设置身份信息。
    /// </summary>
    /// <param name="user">用户信息。</param>
    private void SetIdentity(UserAccount? user)
    {
        CurrentName = user?.EffectiveDisplayName ?? "未登录";
        CurrentMeta = user is null ? "" : $"{user.UserName} · {RoleText(user)}";
    }

    /// <summary>
    /// 通知更新配置规则。
    /// </summary>
    private void NotifyRules()
    {
        RaisePropertyChanged(nameof(HasLength)); RaisePropertyChanged(nameof(HasLettersAndDigits)); RaisePropertyChanged(nameof(IsDifferent));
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
        PasswordError = string.IsNullOrWhiteSpace(Password) ? (IsSwitch ? "请输入所选账号的登录密码。" : "请输入原密码。") : "";
        if (!IsSwitch)
        {
            NewPasswordError = !HasLength ? "新密码长度需为 8–32 位。" : !HasLettersAndDigits ? "新密码需要同时包含字母和数字。" : !IsDifferent ? "新密码不能与原密码相同。" : "";
            ConfirmPasswordError = ConfirmPassword.Length == 0 ? "请再次输入新密码。" : ConfirmPassword != NewPassword ? "两次输入的新密码不一致。" : "";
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
                    "LvAccountUnUse" => "该账号已停用，请联系管理员。",
                    "LvNoAccount" => "该账号已被删除，请重新选择。",
                    "LvPwdNotSet" => "该账号尚未设置密码，请联系管理员。",
                    _ => IsSwitch ? "密码不正确，请重新输入所选账号的密码。" : "原密码不正确，请重新输入。"
                };
                FocusRequested?.Invoke("PasswordInput"); return;
            }
            if (AccountInfo.Instance.User?.Id != _session?.Id)
            { ErrorMessage = "登录身份已变化，请关闭弹窗后重试。"; return; }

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
        catch { ErrorMessage = IsSwitch ? "无法验证账号，请稍后重试。" : "密码未能保存，请重试；若仍失败，请联系管理员。"; }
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
