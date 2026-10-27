using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using BarChip.PermissionControl;
using BarChip.PermissionControl.Enums;
using BarChip.PermissionControl.Models;
using BarChip.PermissionControl.Persistence;
using BarChip.PermissionControl.ViewModels;
using BarChip.PermissionControl.Views;
using BarChip.View.Constant;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Prism.Ioc;
using Prism.Regions;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private sealed class PermissionTestSession : IDisposable
    {
        public static PermissionTestSession Active = null!;
        public readonly LiteDbPermissionStore Store = new(new LiteDbPermissionOptions(":memory:"));
        public readonly UserAccount Admin = Account("admin", true);
        public PermissionTestSession()
        {
            // Deliver Unloaded events before changing the global session for the next isolated host.
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Active = this;
            ApplicationPermissions.Register(Store); Store.UpsertUser(Admin);
            PermissionControlRuntime.ConfigureStore(Store);
            PermissionSession.Current.Configure(Store); AccountInfo.Instance.User = Admin;
        }
        public static UserAccount Account(string id, bool admin = false) => new() { Id = id, UserName = id, DisplayName = id, IsEnabled = true, IsSuperAdministrator = admin, Credential = PasswordCredential.Create("test-only-password") };
        public void Grant(string role, params string[] codes)
        {
            var modules = Store.GetModules().ToDictionary(m => m.Code);
            Store.SaveRoleWithPermissions(new(role, role), codes.Select(c => new PermissionRule(PermissionSubjectType.Role, role, modules[c].Id, PermissionEffect.Allow)));
        }
        public UserAccount User(string id, params string[] roles) { var user = Account(id); Store.SaveUserWithRoles(user, roles); return user; }
        public void Dispose()
        {
            PermissionSession.Current.Clear(); PermissionControlRuntime.ClearConfiguredStore(); AccountInfo.Instance.User = null; Store.Dispose();
        }
    }

    private static void TestPermissionCatalog()
    {
        var session = PermissionTestSession.Active; var store = session.Store;
        Assert(ApplicationPermissions.Pages.Count(p => p.Available) >= 21, "目录必须包含既有 20 个页签和校准页面。");
        Assert(ApplicationPermissions.Pages.Select(p=>p.Code).Distinct().Count()==ApplicationPermissions.Pages.Count(),"页签编码必须唯一。");
        var before = store.GetModules().ToArray(); ApplicationPermissions.Register(store);
        Assert(store.GetModules().SequenceEqual(before), "重复注册改变了现有模块。");
        AccountInfo.Instance.User = null;
        Assert(!PermissionSession.Current.CanAccess(ApplicationPermissions.Parameters), "未登录不能访问模块。");
        var user = session.User("no-role"); AccountInfo.Instance.User = user;
        Assert(!PermissionSession.Current.CanAccess(ApplicationPermissions.Parameters), "无角色默认拒绝。");
        session.Grant("tester", "Test.Parameters.Test"); store.ReplaceUserRoles(user.Id!, new[] { "tester" });
        Assert(PermissionSession.Current.CanAccess(ApplicationPermissions.Parameters), "单页签授权没有保留父菜单。");
        Assert(PermissionSession.Current.CanNavigate("TestConditionView") && !PermissionSession.Current.CanNavigate("FlowConfigurationView"), "授权扩散到兄弟页签。");
        Assert(!PermissionSession.Current.CanAccess("missing"), "未知模块必须拒绝。");
        session.Grant("curves-only", "Test.Parameters.Curves"); store.ReplaceUserRoles(user.Id!, new[] { "curves-only" });
        Assert(PermissionSession.Current.CanNavigate("ConditionBaseView") && PermissionSession.Current.CanNavigate("CurvilinearView")
            && !PermissionSession.Current.CanNavigate("CommonParamView") && !PermissionSession.Current.CanNavigate("FlowConfigurationView"),
            "仅曲线权限未归入工位导航，或错误开放了公共参数及兄弟页签。");
        AccountInfo.Instance.User = session.Admin;
        Assert(!PermissionSession.Current.CanAccess("System.Settings.Factory"), "未开放页面不能授权。");
        using var legacy = new LiteDbPermissionStore(new LiteDbPermissionOptions(":memory:"));
        legacy.UpsertModule(new("existing-id", ApplicationPermissions.Parameters,"原有参数",ModuleType.Page));
        legacy.UpsertRole(new("old-role","旧角色"));
        legacy.ReplaceRolePermissions("old-role", new[] { new PermissionRule(PermissionSubjectType.Role,"old-role","existing-id",PermissionEffect.Allow) });
        ApplicationPermissions.Register(legacy);
        Assert(legacy.GetModules().Single(m=>m.Code==ApplicationPermissions.Parameters).Id=="existing-id", "注册改变已有模块主键。");
        var migratedCount=1+ApplicationPermissions.Leaves(ApplicationPermissions.Parameters).Count(p=>p.Available);
        Assert(legacy.GetPermissionRules(PermissionSubjectType.Role,"old-role").Count==migratedCount, "旧页面权限没有迁移为具体页签。");
        ApplicationPermissions.Register(legacy);
        Assert(legacy.GetPermissionRules(PermissionSubjectType.Role,"old-role").Count==migratedCount, "重复启动重复添加规则。");
    }
    private static void TestPermissionPersistence()
    {
        var s=PermissionTestSession.Active;var store=s.Store;s.Grant("r","Test.Parameters.Test");var user=s.User("u","r");
        var changed=0;store.DataChanged+=(_,_)=>changed++;
        var invalid=PermissionTestSession.Account("bad");
        AssertThrows<InvalidOperationException>(()=>store.SaveUserWithRoles(invalid,new[]{"missing"}));
        Assert(store.GetUsers().All(u=>u.Id!="bad")&&changed==0,"失败事务留下半个账号或发布了事件。");
        AssertThrows<InvalidOperationException>(()=>store.SaveRoleWithPermissions(new("bad-role","错误"),new[]{new PermissionRule(PermissionSubjectType.Role,"bad-role","missing",PermissionEffect.Allow)}));
        Assert(store.GetRoles().All(r=>r.Id!="bad-role"),"规则失败留下半个角色。");
        var module=store.GetModules().Single(m=>m.Code=="Test.Parameters.Test");
        store.SaveRoleWithPermissions(new("deny","拒绝"),new[]{new PermissionRule(PermissionSubjectType.Role,"deny",module.Id,PermissionEffect.Deny)});
        store.ReplaceUserRoles(user.Id!,new[]{"r","deny"});AccountInfo.Instance.User=user;
        Assert(!PermissionSession.Current.CanAccess(module.Code),"多个角色合并绕过明确拒绝。");
        store.UpsertRole(new("deny","拒绝",IsEnabled:false));
        Assert(PermissionSession.Current.CanAccess(module.Code),"停用角色规则仍生效。");
        user.IsEnabled=false;store.UpsertUser(user);Assert(!PermissionSession.Current.CanAccess(module.Code),"停用用户仍可访问。");
        AssertThrows<InvalidOperationException>(()=>store.DeleteRole("r"));
        AssertThrows<InvalidOperationException>(()=>store.DeleteUser(s.Admin.Id!));
    }
    private static void TestPermissionEditor()
    {
        var s=PermissionTestSession.Active;s.Grant("r","Test.Parameters.Test");var user=s.User("editor-user","r");
        var vm=new UsersRolesViewModel(s.Store){Confirm=_=>true};vm.SelectedTab=1;vm.SelectedRole=vm.Roles.Single(r=>r.Id=="r");
        var group=vm.RoleAccess.Single(g=>g.Name=="测试参数");Assert(group.IsSelected is null,"部分页签没有半选状态。");
        var settings=vm.RoleAccess.Single(g=>g.Name=="系统配置");settings.IsSelected=true;
        Assert(settings.IsSelected==true&&settings.Summary=="2 / 2 项可用","未开放页签影响全选或计数。");
        settings.IsSelected=false;
        group.Pages.Single(p=>p.Id=="Test.Parameters.Flow").IsSelected=true;
        vm.SaveCommand.Execute(null);Assert(!vm.IsDirty,"保存失败："+vm.Message);
        using(var service=new PermissionService(s.Store.LoadDataSet()))Assert(service.HasPermission(user.Id!,"Test.Parameters.Flow")&&!service.HasPermission(user.Id!,"Test.Parameters.TemplateCsv"),"页签保存错误。");
        vm.SelectedTab=0;vm.SelectedUser=vm.Users.Single(u=>u.Id==user.Id);vm.DisplayName="已更新";vm.SaveCommand.Execute(null);
        Assert(s.Store.GetUsers().Single(u=>u.Id==user.Id).DisplayName=="已更新"&&s.Store.GetUserRoleIds(user.Id!).Single()=="r","资料和角色没有统一保存。");
        Assert(s.Store.GetUsers().Single(u=>u.Id==user.Id).Credential!.Verify("test-only-password"),"留空密码覆盖已有凭据。");
        vm.DisplayName="未保存";vm.Confirm=_=>false;vm.SelectedTab=1;vm.SelectedUser=vm.Users.Single(u=>u.Id==s.Admin.Id);
        Assert(vm.SelectedTab==0&&vm.SelectedUser?.Id==user.Id&&vm.DisplayName=="未保存"&&vm.IsDirty,"取消切换没有保留原用户草稿。");
        vm.Confirm=_=>true;vm.DiscardCommand.Execute(null);
        vm.NewUserCommand.Execute(null);vm.DisplayName="新用户";vm.LoginName="new-user";vm.Password="test-only-password";vm.RoleChoices.Single(c=>c.Id=="r").IsSelected=true;vm.SaveCommand.Execute(null);
        Assert(s.Store.GetUsers().Any(u=>u.UserName=="new-user"&&u.HasPassword)&&vm.Password=="","新用户未保存或密码未清理。");
        AccountInfo.Instance.User=user;vm.DisplayName="无权修改";vm.SaveCommand.Execute(null);
        Assert(!s.Store.GetUsers().Any(u=>u.DisplayName=="无权修改"),"直接执行命令绕过权限。");
        AccountInfo.Instance.User=s.Admin;
        s.Store.UpsertRole(s.Store.GetRoles().Single(r=>r.Id=="r") with { Name="工程师", Description="参数配置与流程调试" });
        var view=new PermissionManagementView();((UsersRolesViewModel)view.DataContext).Confirm=_=>true;
        using var listener=new BindingErrors();var trace=PresentationTraceSources.DataBindingSource;trace.Listeners.Add(listener);
        try
        {
            using var host=ThemeHost(view);Layout(view);
            var tabs=(TabControl)view.FindName("ManagementTabs");Assert(tabs.Items.Count==2,"界面不是两个页签。");
            tabs.SelectedIndex=1;Layout(view);Assert(Descendants<Expander>(view).Count()>=5,"角色页面未显示实际模块。");
            Assert(Descendants<Button>(view).Single(b=>(string?)b.Content=="＋ 新增角色").ActualWidth>=90,"新增角色按钮被共享样式截断。");
            SaveContrastPreview(view,"users-roles-dark");
            Assert(!listener.Messages.Any(m=>m.Contains("Error:")),string.Join("\n",listener.Messages));
        }
        finally{trace.Listeners.Remove(listener);}
    }
    private static void TestPermissionNewRole()
    {
        var store = PermissionTestSession.Active.Store;
        var vm = new UsersRolesViewModel(store) { Confirm = _ => true, SelectedTab = 1 };
        Assert(store.GetRoles().Count == 0, "测试应从没有角色的账号库开始。");

        vm.NewRoleCommand.Execute(null);
        var draftId = vm.SelectedRole!.Id;
        Assert(vm.HasRole && vm.IsDirty && vm.RoleName == "" && vm.SelectedRole.Name == "",
            "新增角色没有保留可编辑的空白草稿。");
        Assert(vm.RoleAccess.Count == ApplicationPermissions.Groups.Count
            && vm.RoleAccess.SelectMany(g => g.Pages).All(p => !p.IsSelected && p.CanEdit == p.Available),
            "空白角色未展示权限选项，或意外继承了授权。");
        Assert(store.GetRoles().Count == 0, "未保存的角色草稿被写入数据库。");

        foreach (var name in new[] { "", "   " })
        {
            vm.RoleName = name;
            vm.SaveCommand.Execute(null);
            Assert(vm.IsDirty && vm.Message == "请填写角色名称。" && store.GetRoles().Count == 0,
                "空白名称应提示必填并保留草稿，不能保存。");
        }

        vm.RoleName = "  测试员  "; vm.Description = "  测试条件编辑  ";
        vm.RoleAccess.SelectMany(g => g.Pages).Single(p => p.Id == "Test.Parameters.Test").IsSelected = true;
        vm.SaveCommand.Execute(null);
        var saved = store.GetRoles().Single();
        Assert(!vm.IsDirty && saved.Id == draftId && saved.Name == "测试员" && saved.Description == "测试条件编辑",
            "填写名称后未保存原草稿：" + vm.Message);
        var rule = store.GetPermissionRules(PermissionSubjectType.Role, saved.Id).Single();
        Assert(rule.Effect == PermissionEffect.Allow && rule.ModuleId == store.GetModules().Single(m => m.Code == "Test.Parameters.Test").Id,
            "新角色保存了错误的页签权限。");
        AssertThrows<PermissionDataValidationException>(() => new PermissionDataSet(store.GetModules(), store.GetUsers(), new[] { saved with { Name = "" } }));

        vm.NewRoleCommand.Execute(null);
        Assert(vm.SelectedRole!.Id != saved.Id && vm.RoleName == "" && vm.RoleAccess.SelectMany(g => g.Pages).All(p => !p.IsSelected),
            "再次新增沿用了已有角色的名称或权限。");
        vm.RoleName = "放弃的角色"; vm.DiscardCommand.Execute(null);
        Assert(!vm.IsDirty && vm.SelectedRole?.Id == saved.Id && store.GetRoles().Count == 1,
            "撤销新角色草稿影响了已保存角色。");
    }

    private static void TestPermissionNewRoleView()
    {
        var session = PermissionTestSession.Active;
        session.Grant("existing", "Test.Parameters.Flow");
        var view = new PermissionManagementView();
        var vm = (UsersRolesViewModel)view.DataContext; vm.Confirm = _ => true;
        using var host = ThemeHost(view); Layout(view);
        ((TabControl)view.FindName("ManagementTabs")).SelectedIndex = 1; Layout(view);
        var add = Descendants<Button>(view).Single(b => b.Command == vm.NewRoleCommand);
        ((IInvokeProvider)new ButtonAutomationPeer(add)).Invoke(); Layout(view);
        var name = Descendants<TextBox>(view).Single(t => t.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path?.Path == nameof(vm.RoleName));
        Assert(name.IsEnabled && name.Text == "" && vm.HasRole && vm.IsDirty, "点击新增后角色表单未启用。");
        name.Text = "界面新增角色";
        var permission = Descendants<CheckBox>(view).Single(c => c.DataContext is AccessChoice choice && choice.Id == "Test.Parameters.Test");
        ((IToggleProvider)new CheckBoxAutomationPeer(permission)).Toggle(); Layout(view);
        var save = Descendants<Button>(view).Single(b => b.Command == vm.SaveCommand);
        Assert(save.IsEnabled, "填写角色后保存按钮未启用。");
        ((IInvokeProvider)new ButtonAutomationPeer(save)).Invoke(); Layout(view);
        var saved = session.Store.GetRoles().Single(r => r.Name == "界面新增角色");
        Assert(!vm.IsDirty && vm.SelectedRole?.Id == saved.Id && session.Store.GetRoles().Count == 2,
            "真实界面新增保存失败：" + vm.Message);
        var rule = session.Store.GetPermissionRules(PermissionSubjectType.Role, saved.Id).Single();
        Assert(rule.ModuleId == session.Store.GetModules().Single(m => m.Code == "Test.Parameters.Test").Id,
            "界面勾选未保存，或新角色继承了原角色权限。");
    }

    private static void TestPermissionVisibility()
    {
        var s=PermissionTestSession.Active;s.Grant("r","Test.Parameters.Test","System.Settings.Database","Test.Operation.Logs");var user=s.User("visible","r");AccountInfo.Instance.User=user;
        var allowed=new TabItem{Header="allowed"};PermissionGate.SetCode(allowed,"Test.Parameters.Test");
        var denied=new TabItem{Header="denied"};PermissionGate.SetCode(denied,"Test.Parameters.Flow");
        var tabs=new TabControl{Items={denied,allowed},SelectedIndex=0};using(var host=ThemeHost(tabs))
        {
            Layout(tabs);Assert(denied.Visibility==Visibility.Collapsed&&allowed.Visibility==Visibility.Visible,"无权页签仍可见。");
            Assert(tabs.SelectedItem==allowed,"没有回退到第一个可用页签。");
            s.Grant("r","Test.Parameters.Flow");Layout(tabs);Assert(allowed.Visibility==Visibility.Collapsed&&tabs.SelectedItem==denied,"授权变更没有实时刷新。");
            AccountInfo.Instance.User=s.Admin;Layout(tabs);Assert(allowed.Visibility==Visibility.Visible,"切换管理员后入口未恢复。");
            AccountInfo.Instance.User=user;Layout(tabs);
        }
        s.Grant("r","System.Settings.Database");
        var bootstrapper=new NavigationBootstrapper(CreateContext());bootstrapper.Run();
        var system=new SystemSettingView();using(var host=ThemeHost(system))
        {
            Layout(system);var choices=Descendants<RadioButton>(system).ToArray();
            Assert(choices.Single(b=>(string?)b.CommandParameter=="HardwareView").Visibility==Visibility.Collapsed,"硬件配置入口未隐藏。");
            Assert(choices.Single(b=>(string?)b.CommandParameter=="DataBaseView").Visibility==Visibility.Visible,"已授权入口被隐藏。");
        }
        var gate=new Border();BindingOperations.SetBinding(gate,UIElement.VisibilityProperty,new Binding{Source=Visibility.Visible});PermissionGate.SetCode(gate,"Test.Parameters.Flow");using(var host=ThemeHost(gate))
        {Layout(gate);Assert(gate.Visibility==Visibility.Collapsed,"原有可见性绑定绕过权限。");}
    }
    private static void TestPermissionCommands()
    {
        WithParameterFile(path=>
        {
            var s=PermissionTestSession.Active;var root=new Border();
            using var hardware=new HardwareService(path,new HardwareTestFactory());
            var page=new HardwareViewModel(hardware);Complete(()=>page.LoadedCommand.ExecuteAsync(null),root);
            var item=page.AddDevice(BarChip.View.Models.HardwareKind.SourceMeter,"权限测试设备");
            var context=CreateContext();var calibration=new CalibrationViewModel(context);Complete(calibration.InitializeAsync,root);
            AccountInfo.Instance.User=s.User("no-commands");
            Assert(!page.AddDeviceCommand.CanExecute(null)&&!page.CanEditPage&&!calibration.CanEdit,"撤权后操作按钮仍启用。");
            AssertThrows<UnauthorizedAccessException>(()=>page.AddDevice(BarChip.View.Models.HardwareKind.SourceMeter,"越权设备"));
            Complete(async()=>Assert(!await page.SaveDeviceAsync(item),"直接调用保存绕过权限。"),root);
            Complete(()=>page.RemoveDeviceAsync(item),root);Assert(page.Devices.Contains(item),"直接调用删除绕过权限。");
            Assert(hardware.Devices.Count==0,"拒绝写入后硬件目录仍发生变化。");
            AccountInfo.Instance.User=s.Admin;
            Assert(page.AddDeviceCommand.CanExecute(null)&&page.CanEditPage&&calibration.CanEdit,"恢复管理员后按钮仍禁用。");
        });
        WithTemplateFiles(path=>
        {
            var page=TemplatePage(new BarChip.View.Store.AppContext(path));var definition=page.Definition;definition.Name="权限草稿";page.UpdateDefinition(definition.Json());
            AccountInfo.Instance.User=PermissionTestSession.Active.User("no-csv");
            Assert(!page.SaveCommand.CanExecute(null),"CSV 保存按钮没有撤权。");
            AssertThrows<UnauthorizedAccessException>(()=>Complete(page.SavePendingAsync,new Border()));
            Assert(page.IsDirty,"拒绝保存丢弃草稿。");
        });
    }
    private static void TestPermissionNavigation()
    {
        WithParameterFile(path=>
        {
            var s=PermissionTestSession.Active;s.Grant("r","Test.Parameters.Test","System.Settings.Database");var user=s.User("navigate","r");AccountInfo.Instance.User=user;
            var context=new BarChip.View.Store.AppContext(path);context.InitParam.GetAwaiter().GetResult();
            var bootstrapper=new NavigationBootstrapper(context);bootstrapper.Run();
            var loader=new PermissionNavigationLoader((IContainerExtension)bootstrapper.Container);
            var manager=bootstrapper.Manager;var region=new Region();
            var denied=new NavigationContext(region.NavigationService,new Uri("FlowConfigurationView",UriKind.Relative));
            AssertThrows<UnauthorizedAccessException>(()=>loader.LoadContent(region,denied));
            Assert(region.Views.Count()==0,"拒绝前已经创建了页面。");
            var allowedView=loader.LoadContent(region,new NavigationContext(region.NavigationService,new Uri("SystemSettingView",UriKind.Relative)));
            Assert(allowedView is SystemSettingView,"已授权页面没有加载。");
            var root=new ContentControl();RegionManager.SetRegionManager(root,manager);RegionManager.SetRegionName(root,RegionConstant.MainRegion);
            using var host=ThemeHost(root);Layout(root);
            var home=new HomePageViewModel(manager,bootstrapper.Container.Resolve<BarChip.View.Profiles.OnDemandModuleLoader>(),context,new ThemeService(path));Complete(()=>home.LoadedCommand.ExecuteAsync(null),root);
            Assert(home.MenuInfos!.Select(m=>m.ViewName).OrderBy(n=>n).SequenceEqual(new[]{"SystemSettingView","TestSettingView"}),"主菜单没有按子页签过滤。");
            s.Grant("r","System.Settings.Database");Assert(home.MenuInfos!.Count==1&&home.CurrentMenu?.ViewName=="SystemSettingView","模块撤权没有回退主菜单。");
            Layout(root);
            var activeSystem=manager.Regions[RegionConstant.MainRegion].ActiveViews.OfType<SystemSettingView>().Single();
            Assert(((SystemSettingViewModel)activeSystem.DataContext).CurrentView=="DataBaseView","未回退至授权的系统配置页签。");
            s.Grant("r");Layout(root);
            Assert(home.CurrentMenu is null&&!manager.Regions[RegionConstant.MainRegion].ActiveViews.Any(),"全部撤权后仍有可操作页面。");
            AccountInfo.Instance.User=s.Admin;Assert(home.MenuInfos!.Count==4,"管理员菜单没有恢复。");
        });
    }
}
