using BarChip.Language;
using BarChip.PermissionControl.Models;
using Prism.Commands;
using Prism.Mvvm;

namespace BarChip.App;

/// <summary>校验首次设置的管理员密码，并向启动流程提交带盐的凭据。</summary>
public sealed class BootstrapPasswordViewModel : BindableBase
{
    private readonly Action<PasswordCredential> _submit;
    private string _password = string.Empty;
    private string _confirmation = string.Empty;
    private string? _passwordError;
    private string? _confirmationError;

    public BootstrapPasswordViewModel(Action<PasswordCredential> submit)
    {
        _submit = submit;
        SaveCommand = new DelegateCommand(Save);
    }

    public DelegateCommand SaveCommand { get; }

    public string Password
    {
        get => _password;
        set
        {
            if (!SetProperty(ref _password, value)) return;
            PasswordError = null;
            ConfirmationError = null;
        }
    }

    public string Confirmation
    {
        get => _confirmation;
        set
        {
            if (SetProperty(ref _confirmation, value))
                ConfirmationError = null;
        }
    }

    public string? PasswordError
    {
        get => _passwordError;
        private set => SetProperty(ref _passwordError, value);
    }

    public string? ConfirmationError
    {
        get => _confirmationError;
        private set => SetProperty(ref _confirmationError, value);
    }

    private void Save()
    {
        PasswordError = string.IsNullOrWhiteSpace(Password)
            ? LangService.Instance.GetValue("UiNewPasswordMustContainAtLeastOneNonWhitespace")
            : null;
        ConfirmationError = Password != Confirmation
            ? LangService.Instance.GetValue("UiNewPasswordsDoNotMatch")
            : null;
        if (PasswordError is not null || ConfirmationError is not null) return;

        var credential = PasswordCredential.Create(Password);
        Password = string.Empty;
        Confirmation = string.Empty;
        _submit(credential);
    }
}
