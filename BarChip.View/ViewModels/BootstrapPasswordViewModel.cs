using BarChip.Language;
using BarChip.PermissionControl.Models;
using Prism.Commands;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

/// <summary>验证首次设置的管理员密码，向启动流程提交带盐的密码凭据。</summary>
public sealed class BootstrapPasswordViewModel : BindableBase
{
    public BootstrapPasswordViewModel(Action<PasswordCredential> submit)
    {
        SaveCommand = new DelegateCommand(() =>
        {
            PasswordError = string.IsNullOrWhiteSpace(Password)
                ? LangService.Instance.GetValue("UiNewPasswordMustContainAtLeastOneNonWhitespace") : null;
            ConfirmationError = Password != Confirmation
                ? LangService.Instance.GetValue("UiNewPasswordsDoNotMatch") : null;
            if (PasswordError is not null || ConfirmationError is not null) return;

            var credential = PasswordCredential.Create(Password);
            Password = Confirmation = string.Empty;
            submit(credential);
        });
    }

    public DelegateCommand SaveCommand { get; }

    public string Password
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            PasswordError = null;
            ConfirmationError = null;
        }
    } = string.Empty;

    public string Confirmation
    {
        get;
        set { if (SetProperty(ref field, value)) ConfirmationError = null; }
    } = string.Empty;

    public string? PasswordError { get; private set => SetProperty(ref field, value); }
    public string? ConfirmationError { get; private set => SetProperty(ref field, value); }
}
