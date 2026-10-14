using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using BarChip.Language;
using Microsoft.Extensions.Logging;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Models;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using System.Collections.ObjectModel;
using System.Windows;


namespace BarChip.View.ViewModels;

public partial class LoginViewModel : BindableBase, IDialogAware
{
    private readonly IPermissionStore _store;
    private readonly Logger<LoginViewModel> _logger;
    private readonly IPermissionAuthenticationService _authenticationService;
    private UserAccount? _selectedUser;
    private string _password = string.Empty;
    private string? _errorMessage;

    public LoginViewModel(
       IPermissionStore store, Logger<LoginViewModel> logger,
       IPermissionAuthenticationService authenticationService)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _logger = logger;
        _authenticationService = authenticationService ?? throw new ArgumentNullException(nameof(authenticationService));
        ReloadUsers();
    }

    public string Title { get; } = "";

    public event Action<IDialogResult>? RequestClose;

    public ObservableCollection<UserAccount> Users { get; } = [];

    public UserAccount? SelectedUser
    {
        get => _selectedUser;
        set => SetProperty(ref _selectedUser, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    [RelayCommand]
    private void Login()
    {
        var result = _authenticationService.Authenticate(
           SelectedUser?.UserName ?? string.Empty,
           Password);

        if (!result.IsAuthenticated || result.User is null)
        {
            ErrorMessage = LangService.Instance.GetValue(result.ErrorMessage!);
            Growl.Warning(new GrowlInfo { Message = ErrorMessage, ShowCloseButton = true, WaitTime = 2, FlowDirection = FlowDirection.RightToLeft, Token = "Login", ShowDateTime = true });
            return;
        }

        var parameters = new DialogParameters
      {
         { "User", result.User},
      };
        _logger.LogInformation("用户登录:{@DialogParameters}", parameters);
        RequestClose?.Invoke(new DialogResult(ButtonResult.OK, parameters));
    }

    [RelayCommand]
    private void Cancel()
    {
        RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel));
    }

    public bool CanCloseDialog() => true;

    public void OnDialogClosed()
    {
    }

    public void OnDialogOpened(IDialogParameters parameters)
    {
        Password = string.Empty;
        ErrorMessage = null;
        ReloadUsers();
    }

    private void ReloadUsers()
    {
        var selectedUserId = SelectedUser?.Id;
        var users = _store.GetUsers()
           .Where(user => user.IsEnabled == true)
           .ToArray();

        Users.Clear();
        foreach (var user in users)
            Users.Add(user);

        SelectedUser = users.FirstOrDefault(user => user.Id == selectedUserId) ??
                       users.FirstOrDefault();
    }

}
