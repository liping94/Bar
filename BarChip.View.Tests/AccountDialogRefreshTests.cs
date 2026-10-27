using System.Windows.Controls;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using BarChip.PermissionControl;
using BarChip.PermissionControl.ViewModels;
using BarChip.PermissionControl.Views;
using BarChip.View.Enums;
using BarChip.View.ViewModels;
using BarChip.View.Views;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestAccountDialogCreatedUserReopen()
    {
        var session = PermissionTestSession.Active;
        var store = session.Store;
        session.Grant("operators", "Test.Parameters.Test");
        session.User("tester", "operators");
        var management = new PermissionManagementView();
        var editor = (UsersRolesViewModel)management.DataContext;
        editor.Confirm = _ => true;
        string? createdId;
        using (var host = ThemeHost(management))
        {
            var add = Descendants<Button>(management).Single(b => b.Command == editor.NewUserCommand);
            ((IInvokeProvider)new ButtonAutomationPeer(add)).Invoke();
            Layout(management);
            Assert(editor.IsNewUser && editor.HasUser, "实际新增按钮没有创建可编辑的新用户草稿。");
            createdId = editor.SelectedUser!.Id;
            var name = Descendants<TextBox>(management).Single(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path?.Path == nameof(editor.DisplayName));
            var login = Descendants<TextBox>(management).Single(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path?.Path == nameof(editor.LoginName));
            name.Text = "新建用户";
            login.Text = "newly-created";
            ((PasswordBox)management.FindName("UserPasswordBox")).Password = "Created@123";
            var role = Descendants<CheckBox>(management).Single(c => c.DataContext is AccessChoice choice && choice.Id == "operators");
            ((IToggleProvider)new CheckBoxAutomationPeer(role)).Toggle();
            Layout(management);
            var save = Descendants<Button>(management).Single(b => b.Command == editor.SaveCommand);
            Assert(save.IsEnabled, "填写新用户后保存按钮没有启用。");
            ((IInvokeProvider)new ButtonAutomationPeer(save)).Invoke();
            Layout(management);
            Assert(!editor.IsDirty && store.GetUsers().Any(u => u.Id == createdId && u.IsEnabled == true),
                "实际新增用户没有成功保存为启用账号：" + editor.Message);
        }

        var model = new AccountDialogViewModel(store, new PermissionAuthenticationService(store));
        model.Initialize(UserOperation.ChangeAccount);
        var view = new AccountDialogView { DataContext = model };
        using var switchHost = ThemeHost(view);
        var selector = (ComboBox)view.FindName("TargetAccount");
        selector.IsDropDownOpen = true;
        Layout(view);
        Assert(model.Users.Any(u => u.User.Id == createdId), "保存并关闭用户管理后，切换用户弹窗中没有新用户。");
        var account = model.Users.Single(u => u.User.Id == createdId);
        var item = (ComboBoxItem)selector.ItemContainerGenerator.ContainerFromItem(account);
        Assert(Descendants<TextBlock>(item).Any(t => t.Text == account.Label), "新建账号未显示在实际下拉列表中。");
        selector.IsDropDownOpen = false;
    }

    private static void TestAccountDialogUserRefresh()
    {
        var session = PermissionTestSession.Active;
        var store = session.Store;
        session.Grant("operators", "Test.Parameters.Test");
        var existing = session.User("existing", "operators");
        var model = new AccountDialogViewModel(store, new PermissionAuthenticationService(store));
        model.Initialize(UserOperation.ChangeAccount);
        var view = new AccountDialogView { DataContext = model };
        using var host = ThemeHost(view);
        var selector = (ComboBox)view.FindName("TargetAccount");
        model.Password = "test-only-password";

        var management = new PermissionManagementView();
        var editor = (UsersRolesViewModel)management.DataContext;
        editor.NewUserCommand.Execute(null);
        editor.DisplayName = "新增操作员";
        editor.LoginName = "new-operator";
        editor.Password = "NewUser@123";
        editor.RoleChoices.Single(r => r.Id == "operators").IsSelected = true;
        var createdId = editor.SelectedUser!.Id;
        editor.SaveCommand.Execute(null);
        Assert(!editor.IsDirty && store.GetUsers().Any(u => u.Id == createdId), "新增用户没有保存成功：" + editor.Message);
        Layout(view);
        Assert(model.Users.Any(u => u.User.Id == createdId), "新增用户保存后，已打开的切换列表没有刷新。");
        Assert(model.SelectedUser?.User.Id == existing.Id && model.Password == "test-only-password",
            "新增其他账号打断了原有选择或清除了正在输入的密码。");

        selector.IsDropDownOpen = true;
        Layout(view);
        var option = model.Users.Single(u => u.User.Id == createdId);
        var item = (ComboBoxItem)selector.ItemContainerGenerator.ContainerFromItem(option);
        Assert(Descendants<TextBlock>(item).Any(t => t.Text == option.Label), "实际下拉列表没有显示新增账号。");
        selector.IsDropDownOpen = false;
        selector.SelectedItem = option;
        Assert(model.Password == "", "切换到新增账号时保留了上一个账号的密码。");
        model.Password = "NewUser@123";
        editor.DisplayName = "已更新操作员";
        editor.SaveCommand.Execute(null);
        Complete(() => Task.Run(() => store.UpsertRole(store.GetRoles().Single(r => r.Id == "operators") with { Name = "操作员" })), view);
        Assert(model.SelectedUser?.Label == "已更新操作员（new-operator）" && model.SelectedRole == "操作员"
            && model.Password == "NewUser@123", "资料或后台角色变更未刷新，或打断了同一账号的密码输入。");
        AssertAccountSelectionText(selector, model.SelectedUser!.Label);
        Complete(() => model.SubmitCommand.ExecuteAsync(null), view);
        Assert(model.IsSuccess && AccountInfo.Instance.User?.Id == createdId, "新增账号无法验证并切换。");

        AccountInfo.Instance.User = session.Admin;
        model.Initialize(UserOperation.ChangeAccount);
        Assert(model.Users.Any(u => u.User.Id == createdId) && model.Users.All(u => u.User.Id != session.Admin.Id),
            "重新打开弹窗时未显示新增账号，或包含当前登录账号。");
        model.SelectedUser = model.Users.Single(u => u.User.Id == createdId);
        model.Password = "NewUser@123";
        store.DeleteUser(createdId!);
        Assert(model.Users.Count == 1 && model.SelectedUser?.User.Id == existing.Id && model.Password == "",
            "删除当前选中的账号后，列表或密码仍残留旧账号状态。");
        existing.IsEnabled = false;
        store.UpsertUser(existing);
        Assert(model.Users.Count == 0 && selector.Items.Count == 0 && model.SelectedUser is null
            && !model.SubmitCommand.CanExecute(null), "没有可切换账号时仍可提交。");
        existing.IsEnabled = true;
        store.UpsertUser(existing);
        Assert(model.SelectedUser?.User.Id == existing.Id && model.SubmitCommand.CanExecute(null),
            "重新启用账号后没有恢复选择或提交状态。");
    }

    private static void TestAccountDialogRefreshLifecycle()
    {
        var session = PermissionTestSession.Active;
        var store = session.Store;
        var authentication = new PermissionAuthenticationService(store);
        var model = new AccountDialogViewModel(store, authentication);
        model.Initialize(UserOperation.ChangeAccount);
        var beforeOpen = session.User("before-open");
        var view = new AccountDialogView { DataContext = model };
        var root = new Grid();
        root.Children.Add(view);
        using var host = ThemeHost(root);
        Assert(model.Users.Any(u => u.User.Id == beforeOpen.Id), "初始化后新增的账号未在弹窗显示时重新读取。");

        root.Children.Clear();
        Layout(root);
        Assert(!view.IsLoaded, "测试没有卸载弹窗。");
        var whileClosed = session.User("while-closed");
        Assert(model.Users.All(u => u.User.Id != whileClosed.Id), "关闭弹窗后仍在监听账号数据。");
        root.Children.Add(view);
        Layout(root);
        Assert(model.Users.Any(u => u.User.Id == whileClosed.Id), "重新打开弹窗后没有显示关闭期间新增的账号。");

        var replacement = new AccountDialogViewModel(store, authentication);
        replacement.Initialize(UserOperation.ChangeAccount);
        view.DataContext = replacement;
        var afterReplacement = session.User("after-replacement");
        Assert(replacement.Users.Any(u => u.User.Id == afterReplacement.Id)
            && model.Users.All(u => u.User.Id != afterReplacement.Id), "更换弹窗模型后未正确转移数据监听。");
    }
}
