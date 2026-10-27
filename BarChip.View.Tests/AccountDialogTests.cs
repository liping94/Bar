using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using BarChip.PermissionControl;
using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Models;
using BarChip.PermissionControl.Persistence;
using BarChip.View.Services;
using BarChip.View.Uc;
using Prism.Ioc;
using Prism.Modularity;
using Prism.Regions;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void WithAccountStore(Action<LiteDbPermissionStore, string> action)
    {
        WithParameterFile(path =>
        {
            var oldAccount = AccountInfo.Instance.User;
            try
            {
                using var store = new LiteDbPermissionStore(new LiteDbPermissionOptions(path + ".db"));
                store.UpsertUser(new UserAccount { Id = "admin", UserName = "admin", DisplayName = "系统管理员", IsSuperAdministrator = true, Credential = PasswordCredential.Create("Old@1234") });
                store.UpsertUser(new UserAccount { Id = "engineer", UserName = "engineer", DisplayName = "工程师", Credential = PasswordCredential.Create("Engineer@123") });
                store.UpsertUser(new UserAccount { Id = "disabled", UserName = "disabled", IsEnabled = false, Credential = PasswordCredential.Create("Disabled@123") });
                store.UpsertRole(new RoleDefinition("engineer-role", "工程师"));
                store.ReplaceUserRoles("engineer", new[] { "engineer-role" });
                AccountInfo.Instance.User = store.GetUsers().Single(u => u.Id == "admin");
                action(store, path);
            }
            finally
            {
                AccountInfo.Instance.User = oldAccount;
                File.Delete(path + ".db"); File.Delete(path + "-log.db");
            }
        });
    }

    private static void TestAccountDialogAuthentication()
    {
        WithAccountStore((store, path) =>
        {
            var auth = new PermissionAuthenticationService(store);
            var model = new ViewModels.AccountDialogViewModel(store, auth);
            model.Initialize(Enums.UserOperation.ChangeAccount);
            var view = new Views.AccountDialogView { DataContext = model };
            using var host = ThemeHost(view);
            var closeCount = 0;
            model.CloseAction = () => { Assert(!model.IsBusy, "仍在验证时就关闭了弹窗。"); closeCount++; };
            void Submit() => Complete(() => model.SubmitCommand.ExecuteAsync(null), view);
            Assert(model.Users.Count == 1 && model.SelectedUser?.User.Id == "engineer", "切换列表应排除当前账号及禁用账号。");
            Submit(); Assert(model.PasswordError.Length > 0 && AccountInfo.Instance.User?.Id == "admin", "空密码改变了当前身份。");
            model.Password = "wrong"; Submit();
            Assert(!model.Result && model.PasswordError.Contains("不正确") && AccountInfo.Instance.User?.Id == "admin" && closeCount == 0, "错误密码切换了身份或关闭了弹窗。");
            var engineer = store.GetUsers().Single(u => u.Id == "engineer");
            var stale = new ViewModels.AccountDialogViewModel(store, auth);
            stale.Initialize(Enums.UserOperation.ChangeAccount);
            engineer.IsEnabled = false; store.UpsertUser(engineer);
            model.Password = "Engineer@123"; Submit();
            Assert(!model.Result && model.Users.Count == 0 && model.SelectedUser is null && !model.SubmitCommand.CanExecute(null),
                "打开弹窗后被停用的账号仍可选择或提交。");
            stale.Password = "Engineer@123";
            Complete(() => stale.SubmitCommand.ExecuteAsync(null), view);
            Assert(!stale.Result && stale.PasswordError.Contains("停用"), "未刷新的旧账号仍能绕过停用校验。");
            engineer.IsEnabled = true; store.UpsertUser(engineer);
            model.Password = "Engineer@123"; Submit();
            Assert(model.Result && model.IsSuccess && model.Password == "" && AccountInfo.Instance.User?.Id == "engineer", "认证成功后没有同步身份或清除密码。");
            Assert(closeCount == 1 && !model.ShowSuccessPanel && !((StackPanel)view.FindName("SuccessPanel")).IsVisible,
                "切换成功后没有自动关闭，或仍显示成功确认面板。");
            model.Initialize(Enums.UserOperation.ModifyPassword);
            model.Password = "Engineer@123"; model.NewPassword = "short"; model.ConfirmPassword = "different"; Submit();
            Assert(model.NewPasswordError.Length > 0 && model.ConfirmPasswordError.Length > 0, "密码规则或二次确认未生效。");
            model.NewPassword = model.ConfirmPassword = "Engineer@123"; Submit();
            Assert(model.NewPasswordError.Contains("相同"), "允许重复使用原密码。");
            model.NewPassword = model.ConfirmPassword = "Updated@456"; model.Password = "wrong"; Submit();
            Assert(!model.Result && model.PasswordError.Contains("原密码"), "修改密码未验证原密码。");
            model.Password = "Engineer@123"; Submit();
            Assert(model.Result && auth.Authenticate("engineer", "Updated@456").IsAuthenticated && !auth.Authenticate("engineer", "Engineer@123").IsAuthenticated,
                "新密码未持久化或旧密码仍然有效。");
            Assert(closeCount == 1 && model.ShowSuccessPanel, "修改密码的完成流程被账号切换改动影响。");
            Assert(model.Password == "" && model.NewPassword == "" && model.ConfirmPassword == "", "成功后密码残留。");
            Assert(store.GetUserRoleIds("engineer").Single() == "engineer-role" && AccountInfo.Instance.User?.DisplayName == "工程师", "修改密码破坏了角色或用户资料。");
            var proxy = DispatchProxy.Create<IPermissionStore, AccountStoreProxy>();
            ((AccountStoreProxy)(object)proxy).Inner = store;
            var failure = new ViewModels.AccountDialogViewModel(proxy, auth);
            failure.Initialize(Enums.UserOperation.ModifyPassword);
            failure.Password = "Updated@456"; failure.NewPassword = failure.ConfirmPassword = "NotSaved@789";
            var before = AccountInfo.Instance.User;
            ((AccountStoreProxy)(object)proxy).FailWrites = true;
            Complete(() => failure.SubmitCommand.ExecuteAsync(null), view);
            Assert(!failure.Result && !failure.IsSuccess && failure.ErrorMessage.Length > 0 && ReferenceEquals(before, AccountInfo.Instance.User), "保存失败破坏了当前会话。");
            Assert(auth.Authenticate("engineer", "Updated@456").IsAuthenticated && !auth.Authenticate("engineer", "NotSaved@789").IsAuthenticated, "保存失败却更改了持久化密码。");
            var closed = false; failure.CloseAction = () => closed = true; failure.CloseCommand.Execute(null);
            Assert(closed && failure.Password == "" && failure.NewPassword == "", "关闭未清除敏感输入。");
        });
    }

    private static void TestAccountDialogViews()
    {
        WithAccountStore((store, path) =>
        {
            store.UpsertUser(new UserAccount { Id = "operator", UserName = "operator", DisplayName = null,
                Credential = PasswordCredential.Create("Operator@123") });
            var theme = new ThemeService(path);
            var model = new ViewModels.AccountDialogViewModel(store, new PermissionAuthenticationService(store));
            model.Initialize(Enums.UserOperation.ChangeAccount);
            var view = new Views.AccountDialogView { DataContext = model };
            using var host = ThemeHost(view);
            using var errors = new BindingErrors();
            var trace = PresentationTraceSources.DataBindingSource;
            var previous = trace.Switch.Level; trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
            try
            {
                foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
                {
                    Complete(() => theme.SetThemeAsync(mode), view);
                    foreach (var operation in new[] { Enums.UserOperation.ChangeAccount, Enums.UserOperation.ModifyPassword })
                    {
                        model.Initialize(operation); Layout(view);
                        AssertRenderedContrast(view, mode);
                        var password = (AccountPasswordBox)view.FindName("PasswordInput");
                        var masked = (PasswordBox)password.FindName("Masked");
                        var plain = (TextBox)password.FindName("Plain");
                        var reveal = (ToggleButton)password.FindName("Reveal");
                        masked.Password = "Typed@123";
                        Assert(model.Password == "Typed@123", "PasswordBox 未传递输入。");
                        reveal.IsChecked = true; Layout(view);
                        Assert(plain.IsVisible && !masked.IsVisible && plain.Text == "Typed@123", "显隐切换丢失密码。");
                        plain.Text = "Edited@456"; Layout(view);
                        Assert(model.Password == "Edited@456" && masked.Password == "Edited@456", "明文编辑未同步到掩码和模型。");
                        reveal.IsChecked = false;
                        SetControlState(masked, typeof(UIElement), "IsKeyboardFocusedPropertyKey", true);
                        SetControlState(password, typeof(UIElement), "IsKeyboardFocusWithinPropertyKey", true);
                        AssertNoAccountBorders(view);
                        var combo = (ComboBox)view.FindName("TargetAccount");
                        if (model.IsSwitch)
                        {
                            var initialAccount = model.SelectedUser!;
                            AssertAccountSelectionText(combo, initialAccount.Label);
                            var toggle = Descendants<ToggleButton>(combo).Single();
                            foreach (var x in new[] { 15d, combo.ActualWidth / 2, combo.ActualWidth - 15 })
                                Assert(OwnsHit(toggle, combo.InputHitTest(new Point(x, combo.ActualHeight / 2))),
                                    "账号下拉框的图标、文字或箭头区域不能响应点击。");
                            ((IToggleProvider)new ToggleButtonAutomationPeer(toggle)).Toggle(); Layout(view);
                            Assert(combo.IsDropDownOpen, "点击账号下拉按钮没有展开账号列表。");
                            var popup = (Popup)combo.Template.FindName("PART_Popup", combo);
                            AssertNoAccountBorders((FrameworkElement)popup.Child);
                            foreach (var account in model.Users)
                            {
                                var item = (ComboBoxItem)combo.ItemContainerGenerator.ContainerFromItem(account);
                                Assert(Descendants<TextBlock>(item).Any(t => t.Text == account.Label), "账号下拉项未显示用户名称和登录名。");
                            }
                            var option = (ComboBoxItem)combo.ItemContainerGenerator.ContainerFromIndex(0);
                            SetControlState(option, typeof(ComboBoxItem), "IsHighlightedPropertyKey", true);
                            AssertNoAccountBorders((FrameworkElement)popup.Child);
                            var closed = false; model.CloseAction = () => closed = true;
                            PressAccountEscape(view); Assert(!combo.IsDropDownOpen && !closed, "Esc 应先关闭账号下拉。");
                            foreach (var account in model.Users)
                            {
                                combo.SetCurrentValue(Selector.SelectedItemProperty, account); Layout(view);
                                Assert(ReferenceEquals(model.SelectedUser, account), "选择账号未同步到模型。");
                                AssertAccountSelectionText(combo, account.Label);
                            }
                            combo.SetCurrentValue(Selector.SelectedItemProperty, null); Layout(view);
                            Assert(!Descendants<TextBlock>(combo).Any(t => t.IsVisible && !string.IsNullOrWhiteSpace(t.Text)), "清空账号后仍残留选中项文字。");
                            combo.SetCurrentValue(Selector.SelectedItemProperty, initialAccount); Layout(view);
                            AssertAccountSelectionText(combo, initialAccount.Label);
                            PressAccountEscape(view); Assert(closed, "Esc 未关闭账号弹窗。");
                        }
                        model.ClearSensitiveData(); Layout(view);
                        AccountPreview(view, $"account-{operation}-{mode}");
                    }
                }
                Assert(errors.Messages.Count == 0, "账号弹窗绑定错误：" + string.Join("\n", errors.Messages.Take(10)));
            }
            finally { trace.Listeners.Remove(errors); trace.Switch.Level = previous; Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view); }
        });
    }

    private static void TestAccountDialogHomeEntry()
    {
        WithAccountStore((store, path) =>
        {
            var context = CreateContext();
            var bootstrapper = new NavigationBootstrapper(context); bootstrapper.Run();
            var registry = (IContainerRegistry)bootstrapper.Container;
            registry.RegisterInstance<IPermissionStore>(store);
            registry.RegisterInstance<IPermissionAuthenticationService>(new PermissionAuthenticationService(store));
            ApplicationPermissions.Register(store);
            PermissionControlRuntime.ConfigureStore(store);
            PermissionSession.Current.Configure(store);
            var home = new ViewModels.HomePageViewModel(new RegionManager(), new Profiles.OnDemandModuleLoader(null!, new ModuleCatalog()), context, new ThemeService(path));
            var root = new Grid();
            var notifications = new StackPanel(); root.Children.Add(notifications);
            HandyControl.Controls.Growl.SetToken(notifications, "HomePage");
            var window = new Window { Width = 1100, Height = 760, Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false,
                Content = new HandyControl.Controls.DialogContainer { Child = root } };
            HandyControl.Controls.Dialog.SetToken(window, "HomePage");
            try
            {
                window.Show();
                TrialTask(root, async () =>
                {
                    foreach (var operation in new[] { Enums.UserOperation.ChangeAccount, Enums.UserOperation.ModifyPassword })
                    {
                        home.PopupOpen = true;
                        var task = home.PopupItemClickCommand.ExecuteAsync(operation);
                        await AwaitTrial(() => Descendants<Views.AccountDialogView>(window).Any(v => v.IsVisible));
                        Assert(!home.PopupOpen && !task.IsCompleted, "菜单未关闭，或未等待 HandyControl Dialog 结果。");
                        var editor = Descendants<Views.AccountDialogView>(window).Single(v => v.IsVisible);
                        var model = (ViewModels.AccountDialogViewModel)editor.DataContext;
                        Assert(model.IsSwitch == (operation == Enums.UserOperation.ChangeAccount), "菜单打开了错误弹窗。");
                        model.CloseCommand.Execute(null); await task;
                    }
                    Assert(notifications.Children.Count == 0, "取消账号操作却显示成功提示。");

                    var managementTask = home.ShowPolicyCommand.ExecuteAsync(null);
                    await AwaitTrial(() => Descendants<BarChip.PermissionControl.Views.PermissionManagementView>(window).Any(v => v.IsVisible));
                    var management = Descendants<BarChip.PermissionControl.Views.PermissionManagementView>(window).Single(v => v.IsVisible);
                    var users = (BarChip.PermissionControl.ViewModels.UsersRolesViewModel)management.DataContext;
                    users.NewUserCommand.Execute(null);
                    users.DisplayName = "从首页新增";
                    users.LoginName = "home-created";
                    users.Password = "HomeCreated@123";
                    users.RoleChoices.Single(r => r.Id == "engineer-role").IsSelected = true;
                    var createdId = users.SelectedUser!.Id;
                    users.SaveCommand.Execute(null);
                    Assert(!users.IsDirty, "首页用户管理没有保存新账号：" + users.Message);
                    users.CloseCommand.Execute(null);
                    await managementTask;

                    var reopenedTask = home.PopupItemClickCommand.ExecuteAsync(Enums.UserOperation.ChangeAccount);
                    await AwaitTrial(() => Descendants<Views.AccountDialogView>(window).Any(v => v.IsVisible));
                    var reopened = Descendants<Views.AccountDialogView>(window).Single(v => v.IsVisible);
                    var refreshed = (ViewModels.AccountDialogViewModel)reopened.DataContext;
                    Assert(refreshed.Users.Any(u => u.User.Id == createdId), "从首页保存新用户并关闭管理弹窗后，重新打开切换弹窗未读取新用户。");
                    refreshed.SelectedUser = refreshed.Users.Single(u => u.User.Id == createdId);
                    refreshed.Password = "wrong";
                    await refreshed.SubmitCommand.ExecuteAsync(null);
                    Assert(!reopenedTask.IsCompleted && notifications.Children.Count == 0, "验证失败关闭了弹窗或显示了成功提示。");
                    refreshed.Password = "HomeCreated@123";
                    await refreshed.SubmitCommand.ExecuteAsync(null);
                    await AwaitTrial(() => reopenedTask.IsCompleted);
                    await reopenedTask;
                    await AwaitTrial(() => !Descendants<Views.AccountDialogView>(window).Any(v => v.IsVisible));
                    Layout(root);
                    Assert(notifications.Children.Count == 1 && Descendants<TextBlock>(notifications).Any(t => t.Text == "用户已切换：从首页新增"),
                        "账号切换成功后未显示唯一的 Growl 提示。");
                });
            }
            finally
            {
                HandyControl.Controls.Growl.SetToken(notifications, null);
                HandyControl.Controls.Dialog.SetToken(window, null); window.Close();
                PermissionControlRuntime.ConfigureStore(PermissionTestSession.Active.Store);
                PermissionSession.Current.Configure(PermissionTestSession.Active.Store);
            }
        });
    }

    private static void TestAccountCheckboxVisibility()
    {
        WithParameterFile(path =>
        {
            var model = new Uc.UcMetering.ViewModels.RsMeteringViewModel();
            model.AddSectionCommand.Execute(model.AddFunItems[0]);
            model.AddSectionCommand.Execute(model.AddFunItems[1]);
            var view = new Uc.UcMetering.Views.IthMeteringView { DataContext = model, Width = 410, Height = 310 };
            using var host = ThemeHost(view);
            var theme = new ThemeService(path);
            foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
            {
                Complete(() => theme.SetThemeAsync(mode), view);
                var boxes = Descendants<CheckBox>(view).Where(c => Equals(c.Content, "Ith")).ToArray();
                Assert(boxes.Length == 2, "没有生成截图对应的两个 Ith 复选框。");
                foreach (var box in boxes)
                {
                    box.IsChecked = false; SetControlState(box, typeof(UIElement), "IsMouseOverPropertyKey", false);
                    var glyph = (Border)box.Template.FindName("CheckBorder", box);
                    var row = AncestorConditionRow(box);
                    Assert(glyph.IsVisible && glyph.ActualWidth >= 16 && glyph.BorderThickness == new Thickness(0), "复选框隐藏或依赖描边。");
                    Assert(CheckboxContrast(glyph.Background, row.Background) >= 3, $"{mode} 未悬浮时复选框与参数行缺少对比。");
                    box.IsChecked = true; Layout(view);
                    Assert(((System.Windows.Shapes.Path)box.Template.FindName("Mark", box)).IsVisible, "选中未显示勾选标记。");
                    box.IsChecked = false;
                }
                foreach (var input in Descendants<HandyControl.Controls.NumericUpDown>(view))
                {
                    Assert(!Equals(input.Background, AncestorConditionRow(input).Background), "数字输入仍与参数行同色。");
                    SetControlState(input, typeof(UIElement), "IsKeyboardFocusWithinPropertyKey", true);
                    Assert(input.BorderThickness == new Thickness(0), "数字输入聚焦仍显示边框。");
                    SetControlState(input, typeof(UIElement), "IsKeyboardFocusWithinPropertyKey", false);
                }
                Layout(view); AssertRenderedContrast(view, mode); AccountPreview(view, $"metering-checkbox-{mode}");
            }
            Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view);
        });
    }

    private static Border AncestorConditionRow(DependencyObject element)
    {
        while ((element = VisualTreeHelper.GetParent(element)) is not null)
            if (element is Border { Name: "ConditionRow" } border) return border;
        throw new Exception("未找到参数行。");
    }
    private static double CheckboxContrast(Brush a, Brush b)
    {
        static double L(Brush brush)
        {
            var c = ((SolidColorBrush)brush).Color;
            static double V(byte v) => v / 255d <= .04045 ? v / 255d / 12.92 : Math.Pow((v / 255d + .055) / 1.055, 2.4);
            return .2126 * V(c.R) + .7152 * V(c.G) + .0722 * V(c.B);
        }
        return (Math.Max(L(a), L(b)) + .05) / (Math.Min(L(a), L(b)) + .05);
    }
    private static void AssertNoAccountBorders(FrameworkElement view) => Assert(!Descendants<Border>(view).Any(b => b.IsVisible && b.BorderThickness != new Thickness(0)
        && b.BorderBrush is SolidColorBrush { Color: { A: > 0 } }), "账号控件或选中项仍有可见描边。");
    private static void AssertAccountSelectionText(ComboBox combo, string expected)
    {
        var rendered = Descendants<TextBlock>(combo).Where(t => t.IsVisible && !string.IsNullOrWhiteSpace(t.Text)).Select(t => t.Text).ToArray();
        Assert(rendered.Length == 1 && rendered[0] == expected,
            $"账号选择框应显示“{expected}”，实际显示“{string.Join(" / ", rendered)}”。");
    }
    private static void PressAccountEscape(UIElement target) => target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
        PresentationSource.FromVisual(target), 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
    private static void AccountPreview(FrameworkElement view, string name)
    {
        var folder = Environment.GetEnvironmentVariable("BAR_ACCOUNT_PREVIEW_DIR");
        if (string.IsNullOrEmpty(folder)) return;
        Directory.CreateDirectory(folder); Render(view, Path.Combine(folder, name + ".png"));
    }
}

public class AccountStoreProxy : DispatchProxy
{
    public IPermissionStore Inner { get; set; } = null!;
    public bool FailWrites { get; set; }
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (FailWrites && targetMethod!.Name == nameof(IPermissionStore.UpsertUser)) throw new IOException("Test write failure");
        return targetMethod!.Invoke(Inner, args);
    }
}
