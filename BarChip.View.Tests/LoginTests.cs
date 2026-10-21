using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.PermissionControl.Models;
using BarChip.PermissionControl.Persistence;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Prism.Services.Dialogs;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestLoginView()
    {
        WithParameterFile(path =>
        {
            var database = path + ".db";
            var theme = new ThemeService(path);
            try
            {
                using var store = new LiteDbPermissionStore(new LiteDbPermissionOptions(database));
                store.UpsertUser(new UserAccount { Id = "login-preview", UserName = "operator", DisplayName = "管理员",
                    Credential = PasswordCredential.Create("preview-pass") });
                store.UpsertUser(new UserAccount { Id = "login-technician", UserName = "technician", DisplayName = "测试员",
                    Credential = PasswordCredential.Create("preview-pass") });
                store.UpsertUser(new UserAccount { Id = "disabled", UserName = "disabled", IsEnabled = false,
                    Credential = PasswordCredential.Create("disabled-pass") });
                var model = new LoginViewModel(store, new Logger<LoginViewModel>(NullLoggerFactory.Instance),
                    new PermissionAuthenticationService(store));
                var view = new LoginView { DataContext = model };
                using var host = ThemeHost(view);
                model.OnDialogOpened(new DialogParameters());
                model.SelectedUser = model.Users.Single(user => user.Id == "login-preview");
                var account = (ComboBox)view.FindName("LoginAccount");
                var password = (PasswordBox)view.FindName("PasswordInput");
                var submit = (Button)view.FindName("LoginSubmit");
                var cancel = (Button)view.FindName("LoginCancel");
                var form = (Grid)view.FindName("LoginFormPanel");
                password.Password = "preview-pass";
                Layout(view);
                Assert(account.Items.Count == 2 && ReferenceEquals(account.SelectedItem, model.SelectedUser),
                    "登录账号选择未绑定或显示了禁用账号。");
                Assert(model.Password == password.Password, "密码控件未传递到原有登录模型。");
                using var errors = new BindingErrors();
                var trace = PresentationTraceSources.DataBindingSource;
                var previous = trace.Switch.Level;
                trace.Switch.Level = SourceLevels.Warning;
                trace.Listeners.Add(errors);
                try
                {
                    foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
                    {
                        Complete(() => theme.SetThemeAsync(mode), view);
                        AssertRenderedContrast(form, mode);
                        Assert(!Descendants<Border>(form).Any(b => b.IsVisible && b.Opacity > 0
                            && b.BorderThickness != new Thickness(0) && b.BorderBrush is SolidColorBrush { Color: { A: > 0 } }),
                            "登录表单仍通过描边划分区域。");
                        Assert(model.Password == password.Password && account.SelectedItem is not null,
                            "切换主题丢失登录输入。");
                        SaveLoginPreview(view, $"login-{mode.ToString().ToLowerInvariant()}");
                        account.IsDropDownOpen = true;
                        Layout(view);
                        var popup = (Popup)account.Template.FindName("PART_Popup", account);
                        ((FrameworkElement)popup.Child).UpdateLayout();
                        AssertRenderedContrast((FrameworkElement)popup.Child, mode);
                        var popupSurface = (Border)account.Template.FindName("AccountPopupSurface", account);
                        Assert(Math.Abs(popupSurface.ActualWidth - account.ActualWidth) < 1,
                            "账号下拉面板应与完整输入框等宽。");
                        Assert(!Descendants<Border>(popup.Child).Any(b => b.BorderThickness != new Thickness(0)
                            && b.BorderBrush is SolidColorBrush { Color: { A: > 0 } }), "账号下拉仍显示原生描边。");
                        var technician = model.Users.Single(user => user.Id == "login-technician");
                        var secondAccount = (ComboBoxItem)account.ItemContainerGenerator.ContainerFromItem(technician);
                        SetControlState(secondAccount, typeof(ComboBoxItem), "IsHighlightedPropertyKey", true);
                        Layout(view);
                        AssertRenderedContrast((FrameworkElement)popup.Child, mode);
                        SaveLoginPreview((FrameworkElement)popup.Child, $"login-{mode.ToString().ToLowerInvariant()}-accounts");
                        SetControlState(secondAccount, typeof(ComboBoxItem), "IsHighlightedPropertyKey", false);
                        account.SetCurrentValue(ComboBox.SelectedItemProperty, technician);
                        Layout(view);
                        Assert(model.SelectedUser?.Id == "login-technician", "自定义模板没有同步账号选择。");
                        Assert(PressEscape(account).Handled && !account.IsDropDownOpen, "账号下拉未响应 Esc 关闭。");
                        model.SelectedUser = model.Users.Single(user => user.Id == "login-preview");
                        Layout(view);
                    }
                    LangService.Instance.SwitchLang("en-US");
                    Layout(view);
                    SaveLoginPreview(view, "login-light-english");
                    LangService.Instance.SwitchLang("zh-CN");
                    IDialogResult? result = null;
                    model.RequestClose += value => result = value;
                    password.Password = "wrong-password";
                    submit.Command.Execute(null);
                    Assert(result is null && !string.IsNullOrWhiteSpace(model.ErrorMessage), "错误密码不应关闭登录页。");
                    password.Password = "preview-pass";
                    submit.Command.Execute(null);
                    Assert(result?.Result == ButtonResult.OK && result.Parameters.GetValue<UserAccount>("User").Id == "login-preview",
                        "登录按钮未沿用原有认证结果与用户参数。");
                    cancel.Command.Execute(null);
                    Assert(result?.Result == ButtonResult.Cancel, "取消按钮未返回原有取消结果。");
                    Assert(errors.Messages.Count == 0, "登录页绑定错误：" + string.Join("\n", errors.Messages.Take(8)));
                }
                finally
                {
                    trace.Listeners.Remove(errors); trace.Switch.Level = previous;
                    LangService.Instance.SwitchLang("zh-CN");
                    Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view);
                }
            }
            finally { File.Delete(database); }
        });
    }

    private static void SaveLoginPreview(FrameworkElement view, string name)
    {
        var directory = Environment.GetEnvironmentVariable("BAR_LOGIN_PREVIEW_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        Render(view, Path.Combine(directory, name + ".png"));
    }
}
