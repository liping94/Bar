using CommunityToolkit.Mvvm.Input;
using BarChip.Language;
using BarChip.Share.Services;
using Microsoft.Extensions.Logging;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Models;
using Prism.Mvvm;
using Prism.Services.Dialogs;
using System.Collections.ObjectModel;


namespace BarChip.View.ViewModels;

public partial class LoginViewModel : BindableBase, IDialogAware
{
    private readonly IPermissionStore _store;
    private readonly Logger<LoginViewModel> _logger;
    private readonly IPermissionAuthenticationService _authenticationService;
    private readonly INotificationService _notifications;
    private UserAccount? _selectedUser;
    private string _password = string.Empty;
    private string? _errorMessage;

    /// <summary>
    /// 初始化 LoginViewModel 实例。
    /// </summary>
    /// <param name="store">持久化存储。</param>
    /// <param name="logger">日志记录器。</param>
    /// <param name="authenticationService">账号认证服务。</param>
    /// <param name="notifications">消息提示服务。</param>
    public LoginViewModel(
       IPermissionStore store, Logger<LoginViewModel> logger,
       IPermissionAuthenticationService authenticationService,
       INotificationService notifications)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _logger = logger;
        _authenticationService = authenticationService ?? throw new ArgumentNullException(nameof(authenticationService));
        _notifications = notifications ?? throw new ArgumentNullException(nameof(notifications));
        ReloadUsers();
    }

    /// <summary>
    /// 标题。
    /// </summary>
    public string Title { get; } = "";

    public event Action<IDialogResult>? RequestClose;

    /// <summary>
    /// 用户集合。
    /// </summary>
    public ObservableCollection<UserAccount> Users { get; } = [];

    /// <summary>
    /// 当前选中的用户信息。
    /// </summary>
    public UserAccount? SelectedUser
    {
        get => _selectedUser;
        set => SetProperty(ref _selectedUser, value);
    }

    /// <summary>
    /// 密码。
    /// </summary>
    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    /// <summary>
    /// 错误说明。
    /// </summary>
    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    /// <summary>
    /// 验证用户凭据并返回登录结果。
    /// </summary>
    [RelayCommand]
    private void Login()
    {
        var result = _authenticationService.Authenticate(
           SelectedUser?.UserName ?? string.Empty,
           Password);

        if (!result.IsAuthenticated || result.User is null)
        {
            ErrorMessage = LangService.Instance.GetValue(result.ErrorMessage!);
            _notifications.Warning(ErrorMessage, waitTime: 2, showCloseButton: true, showDateTime: true);
            return;
        }

        var parameters = new DialogParameters
      {
         { "User", result.User},
      };
       
        _logger.LogInformation(LangService.Instance.GetValue("UiUserLoginDialogParameters"), parameters);
        RequestClose?.Invoke(new DialogResult(ButtonResult.OK, parameters));
    }

    /// <summary>
    /// 取消当前操作。
    /// </summary>
    [RelayCommand]
    private void Cancel()
    {
        RequestClose?.Invoke(new DialogResult(ButtonResult.Cancel));
    }

    /// <summary>
    /// 判断当前登录窗口是否允许关闭。
    /// </summary>
    /// <returns>当前登录窗口是否允许关闭的判断结果。</returns>
    public bool CanCloseDialog() => true;

    /// <summary>
    /// 接收登录对话框关闭通知，当前无需额外清理。
    /// </summary>
    public void OnDialogClosed()
    {
    }

    /// <summary>
    /// 根据打开参数初始化对话框。
    /// </summary>
    /// <param name="parameters">配置参数。</param>
    public void OnDialogOpened(IDialogParameters parameters)
    {
        Password = string.Empty;
        ErrorMessage = null;
        ReloadUsers();
    }

    /// <summary>
    /// 重新加载用户集合。
    /// </summary>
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
