using System.Collections.ObjectModel;
using BarChip.PermissionControl;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Models;
using BarChip.View.Enums;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

/// <summary>Uses the same authentication and hashed credential store as the login page.</summary>
public partial class AccountDialogViewModel(IPermissionStore store, IPermissionAuthenticationService authentication) : BindableBase, IDialogResultable<bool>
{
    private UserAccount? _session;
    public ObservableCollection<AccountOption> Users { get; } = new();
    public bool IsSwitch { get; private set; }
    public string Title => IsSwitch ? "切换用户" : "修改密码";
    public string SubmitText => IsBusy ? (IsSwitch ? "正在验证…" : "正在保存…") : (IsSwitch ? "验证并切换" : "保存新密码");
    public string PasswordLabel => IsSwitch ? "登录密码" : "原密码";
    public string PasswordPlaceholder => IsSwitch ? "请输入所选账号的密码" : "请输入当前密码";
    public string CurrentName { get; private set => SetProperty(ref field, value); } = "";
    public string CurrentMeta { get; private set => SetProperty(ref field, value); } = "";
    public AccountOption? SelectedUser
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            Password = ""; PasswordError = ""; ErrorMessage = "";
            RaisePropertyChanged(nameof(SelectedRole)); SubmitCommand.NotifyCanExecuteChanged();
        }
    }
    public string SelectedRole => SelectedUser?.RoleText ?? "没有可切换的其他启用账号";
    public string Password
    {
        get;
        set { if (SetProperty(ref field, value)) { PasswordError = ""; NotifyRules(); } }
    } = "";
    public string NewPassword
    {
        get;
        set { if (SetProperty(ref field, value)) { NewPasswordError = ""; ConfirmPasswordError = ""; NotifyRules(); } }
    } = "";
    public string ConfirmPassword
    {
        get;
        set { if (SetProperty(ref field, value)) ConfirmPasswordError = ""; }
    } = "";
    public bool HasLength => NewPassword.Length is >= 8 and <= 32;
    public bool HasLettersAndDigits => NewPassword.Any(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z') && NewPassword.Any(c => c is >= '0' and <= '9');
    public bool IsDifferent => Password.Length > 0 && NewPassword.Length > 0 && Password != NewPassword;
    public string PasswordError { get; private set => SetProperty(ref field, value); } = "";
    public string NewPasswordError { get; private set => SetProperty(ref field, value); } = "";
    public string ConfirmPasswordError { get; private set => SetProperty(ref field, value); } = "";
    public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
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
    public bool CanEdit => !IsBusy && !IsSuccess;
    public bool IsSuccess
    {
        get;
        private set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(CanEdit)); SubmitCommand.NotifyCanExecuteChanged(); } }
    }
    public string SuccessTitle => IsSwitch ? "用户已切换" : "密码修改成功";
    public bool Result { get; set; }
    public Action? CloseAction { get; set; }
    public event Action<string>? FocusRequested;

    public void Initialize(UserOperation operation)
    {
        IsSwitch = operation == UserOperation.ChangeAccount;
        _session = AccountInfo.Instance.User;
        ClearSensitiveData(); IsSuccess = false; Result = false; ErrorMessage = "";
        Users.Clear();
        try
        {
            SetIdentity(_session);
            foreach (var user in store.GetUsers().Where(u => u.IsEnabled == true && u.Id != _session?.Id))
                Users.Add(new AccountOption(user, RoleText(user)));
            SelectedUser = Users.FirstOrDefault();
            if (_session is null) ErrorMessage = "当前登录信息已失效，请重新登录。";
        }
        catch { ErrorMessage = "无法读取账号信息，请关闭弹窗后重试。"; }
        foreach (var name in new[] { nameof(IsSwitch), nameof(Title), nameof(SubmitText), nameof(PasswordLabel), nameof(PasswordPlaceholder), nameof(SelectedRole), nameof(SuccessTitle) })
            RaisePropertyChanged(name);
        SubmitCommand.NotifyCanExecuteChanged();
    }

    private string RoleText(UserAccount user)
    {
        if (user.IsSuperAdministrator) return "超级管理员";
        var ids = store.GetUserRoleIds(user.Id!);
        var roles = store.GetRoles().Where(r => r.IsEnabled && ids.Contains(r.Id)).Select(r => r.Name).ToArray();
        return roles.Length > 0 ? string.Join("、", roles) : "未分配角色";
    }

    private void SetIdentity(UserAccount? user)
    {
        CurrentName = user?.EffectiveDisplayName ?? "未登录";
        CurrentMeta = user is null ? "" : $"{user.UserName} · {RoleText(user)}";
    }

    private void NotifyRules()
    {
        RaisePropertyChanged(nameof(HasLength)); RaisePropertyChanged(nameof(HasLettersAndDigits)); RaisePropertyChanged(nameof(IsDifferent));
    }

    public void ClearSensitiveData() { Password = ""; NewPassword = ""; ConfirmPassword = ""; }
    private bool CanSubmit() => CanEdit && _session is not null && (!IsSwitch || SelectedUser is not null);
    private bool CanClose() => !IsBusy;
    [RelayCommand(CanExecute = nameof(CanClose))]
    private void Close() { ClearSensitiveData(); CloseAction?.Invoke(); }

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
            FocusRequested?.Invoke("SuccessClose");
        }
        catch { ErrorMessage = IsSwitch ? "无法验证账号，请稍后重试。" : "密码未能保存，请重试；若仍失败，请联系管理员。"; }
        finally { IsBusy = false; }
    }
}

public sealed record AccountOption(UserAccount User, string RoleText)
{
    public string Label => $"{User.EffectiveDisplayName}（{User.UserName}）";
}
