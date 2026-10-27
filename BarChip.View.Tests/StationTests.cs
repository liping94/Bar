using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using AutoMapper;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Models;
using BarChip.View.Profiles;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Prism.DryIoc;
using Prism.Ioc;
using Prism.Modularity;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestStationMigration()
    {
        var fresh = new ProcessCondition();
        Assert(fresh.StationConditions.Count == 0, "新配置不应创建默认工位。");
        var context = CreateContext();
        var page = CreateMeteringPage(context);
        page.Cards[0].AddSectionCommand.Execute(page.Cards[0].AddFunItems[0]);
        ((SimpleConditionItem)page.Cards[0].Condition.ConditionItems[0]).Start = 123;
        var json = JObject.Parse(JsonConvert.SerializeObject(context.Condition,
            new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto }));
        foreach (var station in (JArray)json["StationConditions"]!)
        {
            ((JObject)station).Remove("Id");
            ((JObject)station).Remove("Info");
        }

        WithParameterFile(path =>
        {
            File.WriteAllText(path, json.ToString());
            var originalFile = File.ReadAllText(path);
            var loaded = new AppContext(path);
            loaded.InitParam.GetAwaiter().GetResult();
            var stations = loaded.Condition!.StationConditions;
            Assert(stations[0].Info is { Description: "工位1", Prefix: "", Index: 0 }
                && stations[1].Info is { Description: "工位2", Prefix: "", Index: 1 }, "旧文件默认信息不正确。");
            Assert(stations.All(s => s.Id != Guid.Empty) && stations.Select(s => s.Id).Distinct().Count() == 2,
                "旧工位未补齐唯一 ID。");
            Assert(((SimpleConditionItem)CreateMeteringPage(loaded).Cards[0].Condition.ConditionItems[0]).Start == 123,
                "迁移丢失已有计量参数。");
            Assert(File.ReadAllText(path) == originalFile, "初始化迁移不得自动保存。");

            var ids = stations.Select(s => s.Id).ToArray();
            Assert(loaded.SaveAsync().GetAwaiter().GetResult(), "迁移保存失败。");
            var reopened = new AppContext(path);
            reopened.InitParam.GetAwaiter().GetResult();
            Assert(reopened.Condition!.StationConditions.Select(s => s.Id).SequenceEqual(ids), "重启改变了 ID。");

            stations[1].Id = stations[0].Id;
            Assert(loaded.SaveAsync().GetAwaiter().GetResult(), "重复 ID 测试文件写入失败。");
            var invalidFile = File.ReadAllText(path);
            var invalid = new AppContext(path);
            AssertThrows<InvalidDataException>(() => invalid.InitParam.GetAwaiter().GetResult());
            Assert(invalid.Condition is null && File.ReadAllText(path) == invalidFile, "无效配置不得发布或被默认配置覆盖。");
        });

        var one = new ProcessCondition();
        one.StationConditions.Add(new StationCondition());
        one.NormalizeStations();
        Assert(one.StationConditions.Count == 1, "单工位迁移不应增删工位。");
        var model = one.StationConditions.Single();
        var id = model.Id;
        model.Info!.Description = "";
        model.Info.Prefix = "X";
        model.Info.Index = 17;
        one.NormalizeStations();
        Assert(model.Id == id && model.Info is { Description: "", Prefix: "X", Index: 17 },
            "再次迁移覆盖了已有信息。");
    }

    private static void TestStationNavigation()
    {
        FlowResources();
        WithParameterFile(path =>
        {
            var context = new AppContext(path);
            context.InitParam.GetAwaiter().GetResult();
            var bootstrapper = new NavigationBootstrapper(context);
            bootstrapper.Run();
            var manager = bootstrapper.Manager;
            var root = new ContentControl();
            RegionManager.SetRegionManager(root, manager);
            RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            using var host = new HwndSource(new HwndSourceParameters("StationNavigationTests")
            {
                Width = 1000, Height = 700, PositionX = -32000, PositionY = -32000,
                WindowStyle = unchecked((int)0x80000000)
            });
            host.RootVisual = root;
            Layout(root);
            using var listener = new BindingErrors();
            var trace = PresentationTraceSources.DataBindingSource;
            var oldLevel = trace.Switch.Level;
            trace.Switch.Level = SourceLevels.Warning;
            trace.Listeners.Add(listener);
            var notifications = new StackPanel();
            HandyControl.Controls.Growl.SetToken(notifications, "HomePage");
            try
            {
                Request(manager, RegionConstant.MainRegion, nameof(TestSettingView));
                Layout(root);
                var settingView = (TestSettingView)manager.Regions[RegionConstant.MainRegion].ActiveViews.Single();
                var setting = (TestSettingViewModel)settingView.DataContext;
                Assert(ReferenceEquals(setting.Stations, context.Condition!.StationConditions),
                    "页面必须直接绑定保存集合。");
                Assert(ActiveView(manager, RegionConstant.TestSettingContentRegion) is CommonParamView,
                    "无工位应自动显示公共参数页。");
                Assert(Descendants<Button>(settingView).Any(b => ReferenceEquals(b.Command, setting.SaveDataCommand)),
                    "保存按钮未接入命令。");

                var a = setting.AddStation(new StationInfoBase { Description = "A", Prefix = "a", Index = 0 });
                Layout(root);
                var containerView = (ConditionBaseView)ActiveView(manager, RegionConstant.TestSettingContentRegion);
                var container = (ConditionBaseViewModel)containerView.DataContext;
                Assert(ActiveView(manager, RegionConstant.ConditionRegion) is TestConditionView,
                    "首次进入未在嵌套区域创建后导航默认子页。");
                var b = setting.AddStation(new StationInfoBase { Description = "B", Prefix = "b", Index = 1 });
                var c = setting.AddStation(new StationInfoBase { Description = "C", Prefix = "c", Index = 2 });
                Assert(setting.Stations!.Count == 3, "配置工位不应受物理工位数量限制。");

                var stationList = Descendants<ListBox>(settingView).Single(l => ReferenceEquals(l.ItemsSource, setting.Stations));
                stationList.SetCurrentValue(Selector.SelectedItemProperty, a);
                var tabs = Descendants<ListBox>(containerView).Single(l => ReferenceEquals(l.ItemsSource, container.Items));
                var save = (Button)settingView.FindName("SaveParametersButton");
                var unsaved = (TextBlock)settingView.FindName("UnsavedMarker");
                var saveBounds = new Rect(save.TranslatePoint(new Point(), settingView), save.RenderSize);
                Assert(saveBounds.Top < 65
                    && containerView.TranslatePoint(new Point(0, containerView.ActualHeight), settingView).Y >= settingView.ActualHeight - 24,
                    "保存按钮应位于顶部，底部仅保留面板内边距。");
                Assert(unsaved.Visibility == Visibility.Visible && unsaved.Text == "*", "未保存修改没有显示星号。");
                var markerBounds = new Rect(unsaved.TranslatePoint(new Point(), settingView), unsaved.RenderSize);
                Assert(markerBounds.Left > saveBounds.Right - 20 && markerBounds.Top < saveBounds.Top && !unsaved.IsHitTestVisible,
                    "星号没有位于保存按钮右上角或遮挡点击。");
                tabs.SetCurrentValue(Selector.SelectedItemProperty, container.Items[1]);
                Layout(root);
                var meteringView = (MeteringConditionView)ActiveView(manager, RegionConstant.ConditionRegion);
                var metering = (MeteringConditionViewModel)meteringView.DataContext;
                var aCard = metering.Cards[0].Condition;
                metering.Cards[0].AddSectionCommand.Execute(metering.Cards[0].AddFunItems[0]);
                var aRow = (SimpleConditionItem)aCard.ConditionItems[0];
                aRow.Start = 11;
                aCard.Func = metering.Cards[0].FuncItems[1];

                // 直接操作生产模板的单选按钮，覆盖鼠标选择触发的绑定顺序。
                Descendants<RadioButton>(stationList).Single(r => ReferenceEquals(r.DataContext, b))
                    .SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                Layout(root);
                Assert(ReferenceEquals(ActiveView(manager, RegionConstant.TestSettingContentRegion), containerView)
                    && ReferenceEquals(ActiveView(manager, RegionConstant.ConditionRegion), meteringView),
                    "切换工位必须复用同类型视图和容器。");
                Assert(ReferenceEquals(metering.Station, b) && !ReferenceEquals(metering.Cards[0].Condition, aCard),
                    "当前子页没有刷新到 B 或串用 A 的配置。");
                var bCard = metering.Cards[0].Condition;
                metering.Cards[0].AddSectionCommand.Execute(metering.Cards[0].AddFunItems[0]);
                ((SimpleConditionItem)bCard.ConditionItems[0]).Start = 22;
                stationList.SetCurrentValue(Selector.SelectedItemProperty, a);
                Layout(root);
                Assert(ReferenceEquals(metering.Cards[0].Condition, aCard) && aRow.Start == 11,
                    "切回 A 丢失未保存数据。");
                var aId = a.Id;
                var aInfo = a.Info;
                setting.UpdateStation(a, new StationInfoBase { Description = "改名 A", Prefix = "new", Index = 99 });
                setting.Stations.Move(0, 1);
                Assert(a.Id == aId && ReferenceEquals(a.Info, aInfo) && ReferenceEquals(metering.Cards[0].Condition, aCard),
                    "编辑或排序改变了工位身份。");

                // 所有子页接收相同上下文，稍后验证未显示页面也会清理。
                foreach (var tab in container.Items)
                {
                    container.CurrentPage = tab;
                    Layout(root);
                    Assert(ReferenceEquals(((StationPageViewModel)((FrameworkElement)ActiveView(
                        manager, RegionConstant.ConditionRegion)).DataContext).Station, a), "子页未接收工位上下文。");
                }
                var inactivePages = manager.Regions[RegionConstant.ConditionRegion].Views
                    .OfType<FrameworkElement>().Select(v => v.DataContext).OfType<StationPageViewModel>().ToArray();
                var flow = inactivePages.OfType<FlowConfigurationViewModel>().Single();
                Assert(ScrollViewer.GetHorizontalScrollBarVisibility(tabs) == ScrollBarVisibility.Auto,
                    "新增流程页签应支持横向滚动。");
                SaveFlowPreview(root, "flow-floating-save.png");
                container.CurrentPage = container.Items[1];
                setting.CurrentStation = b;
                Layout(root);
                Complete(setting.SaveParametersAsync, root);
                Layout(notifications);
                Assert(Descendants<TextBlock>(notifications).Any(text => text.Text == "保存成功"), "保存未显示成功通知。");
                Assert(!setting.HasStationChanges, "保存成功后应清除未保存状态。");
                Assert(unsaved.Visibility == Visibility.Collapsed, "保存成功后星号仍显示。");
                Assert(new Rect(save.TranslatePoint(new Point(), settingView), save.RenderSize) == saveBounds, "星号显隐改变保存按钮的位置或尺寸。");
                flow.AddAction(flow.Services.Catalog.Find("builtin.log")!, new Point(230, 100));
                Assert(setting.HasStationChanges, "流程编辑未接入父页面的未保存提示。");
                aRow.End = 42; // 修改当前未显示的工位，保存仍应包含它。
                Complete(setting.SaveParametersAsync, root);
                Assert(!setting.HasStationChanges, "统一保存未清除流程的未保存状态。");
                var saved = new AppContext(path);
                saved.InitParam.GetAwaiter().GetResult();
                var savedA = saved.Condition!.StationConditions.Single(s => s.Id == a.Id);
                var savedB = saved.Condition.StationConditions.Single(s => s.Id == b.Id);
                Assert(savedA.FlowConfiguration!.Nodes.Any(n => n.ActionId == "builtin.log"),
                    "统一保存未包含隐藏工位的流程草稿。");
                Assert(savedA.Info is { Description: "改名 A", Prefix: "new", Index: 99 }
                    && savedA.MeteringCondition!.Items![0].ConditionItems[0] is SimpleConditionItem { Start: 11, End: 42 }
                    && savedB.MeteringCondition!.Items![0].ConditionItems[0] is SimpleConditionItem { Start: 22 },
                    "当前显示 B 时没有保存所有工位修改。");

                using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    notifications.Children.Clear();
                    Complete(setting.SaveParametersAsync, root);
                    Layout(notifications);
                    Assert(Descendants<TextBlock>(notifications).Any(text => text.Text.StartsWith("保存失败"))
                           && ReferenceEquals(metering.Cards[0].Condition, bCard),
                        "保存失败应报告错误并保留编辑对象。");
                }

                // 系统设置使用不同区域，反复进入测试设置保留内存数据和当前页签。
                Request(manager, RegionConstant.MainRegion, nameof(SystemSettingView));
                Layout(root);
                Assert(manager.Regions.ContainsRegionWithName(RegionConstant.SystemSetting), "系统区域未加载。");
                Request(manager, RegionConstant.MainRegion, nameof(TestSettingView));
                Layout(root);
                Assert(ReferenceEquals(ActiveView(manager, RegionConstant.ConditionRegion), meteringView)
                    && ReferenceEquals(metering.Cards[0].Condition, bCard), "重新进入丢失当前工位或页签。");

                setting.RemoveStation(a); // 非当前工位，且多个隐藏子页仍指向 A。
                Layout(root);
                Assert(ReferenceEquals(setting.CurrentStation, b) && ReferenceEquals(metering.Cards[0].Condition, bCard),
                    "删除非当前工位改变了当前页面。");
                Assert(inactivePages.Where(p => !ReferenceEquals(p, metering)).All(p => p.Station is null),
                    "删除没有清除未显示子页的工位引用。");
                Assert(File.ReadAllText(path).Contains(aId.ToString()), "删除操作不应立即写入文件。");

                setting.RemoveStation(b); // 排序后的 B 在首位，选中后面的 C。
                Layout(root);
                Assert(ReferenceEquals(setting.CurrentStation, c) && ReferenceEquals(metering.Station, c),
                    "删除当前工位后没有选择相邻工位并刷新当前子页。");
                Assert(metering.Cards.All(card => !ReferenceEquals(card.Condition, bCard)), "卡片仍持有被删除的配置。");
                var childRegion = manager.Regions[RegionConstant.ConditionRegion];
                setting.RemoveStation(c);
                Layout(root);
                Assert(setting.CurrentStation is null && metering.Station is null && metering.Cards.Count == 0,
                    "删除最后工位后没有清空页面引用。");
                Assert(ActiveView(manager, RegionConstant.TestSettingContentRegion) is CommonParamView,
                    "删除最后工位后没有切回公共参数。");
                Assert(!childRegion.NavigationService.Journal.CanGoBack
                    && !manager.Regions[RegionConstant.TestSettingContentRegion].NavigationService.Journal.CanGoBack,
                    "删除后仍可回退到过期工位历史。");
                Complete(setting.SaveParametersAsync, root);
                var empty = new AppContext(path);
                empty.InitParam.GetAwaiter().GetResult();
                Assert(empty.Condition!.StationConditions.Count == 0, "保存并重启后删除的工位又出现了。");

                var d = setting.AddStation(new StationInfoBase { Description = "D" });
                Layout(root);
                var e = setting.AddStation(new StationInfoBase { Description = "E" });
                Layout(root);
                setting.RemoveStation(e);
                Layout(root);
                Assert(ReferenceEquals(setting.CurrentStation, d), "删除末尾当前工位后应选择前一个。");
                var invalidResult = Request(manager, RegionConstant.ConditionRegion, nameof(MeteringConditionView),
                    StationNavigation.For(Guid.NewGuid()), expectSuccess: false);
                Assert(invalidResult.Result == false && metering.Station is null && metering.Cards.Count == 0,
                    "无效工位导航必须失败且清空旧数据。");
                Request(manager, RegionConstant.TestSettingContentRegion, nameof(ConditionBaseView),
                    new NavigationParameters(), expectSuccess: false);
                Layout(root);
                Assert(!string.IsNullOrWhiteSpace(container.NavigationError), "无效容器导航未报告失败。");
                setting.CurrentStation = null;
                Layout(root);
                Assert(ActiveView(manager, RegionConstant.TestSettingContentRegion) is CommonParamView,
                    "空选择未返回公共页。");
                Assert(listener.Messages.Count == 0, string.Join(Environment.NewLine, listener.Messages));
            }
            finally
            {
                trace.Listeners.Remove(listener);
                trace.Switch.Level = oldLevel;
                HandyControl.Controls.Growl.SetToken(notifications, null);
                host.RootVisual = null;
                RegionManager.SetRegionManager(root, null);
                ContainerLocator.ResetContainer();
            }
        });
    }

    private static object ActiveView(IRegionManager manager, string region) =>
        manager.Regions[region].ActiveViews.Single();

    private static void TestRestoredNavigation()
    {
        WithParameterFile(path =>
        {
            var original = CreateContext();
            var card = CreateMeteringPage(original).Cards[0];
            card.AddSectionCommand.Execute(card.AddFunItems[0]);
            ((SimpleConditionItem)card.Condition.ConditionItems[0]).Start = 88;
            original.Condition!.StationConditions[0].Info!.Description = "恢复的工位";
            var writer = new AppContext(path) { Condition = original.Condition };
            Assert(writer.SaveAsync().GetAwaiter().GetResult(), "恢复测试配置写入失败。");
            var context = new AppContext(path);
            context.InitParam.GetAwaiter().GetResult();
            var bootstrapper = new NavigationBootstrapper(context);
            bootstrapper.Run();
            var manager = bootstrapper.Manager;
            var root = new ContentControl();
            RegionManager.SetRegionManager(root, manager);
            RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            using var host = new HwndSource(new HwndSourceParameters("RestoredStationTests")
            {
                Width = 1000, Height = 700, PositionX = -32000, PositionY = -32000,
                WindowStyle = unchecked((int)0x80000000)
            });
            host.RootVisual = root;
            try
            {
                Layout(root);
                Request(manager, RegionConstant.MainRegion, nameof(TestSettingView));
                Layout(root);
                var setting = (TestSettingViewModel)((FrameworkElement)ActiveView(manager, RegionConstant.MainRegion)).DataContext;
                var station = context.Condition!.StationConditions[0];
                Assert(ReferenceEquals(setting.CurrentStation, station) && station.Info!.Description == "恢复的工位",
                    "首次进入未选中并反显已保存的第一个工位。");
                var container = (ConditionBaseViewModel)((FrameworkElement)ActiveView(manager,
                    RegionConstant.TestSettingContentRegion)).DataContext;
                container.CurrentPage = container.Items[1];
                Layout(root);
                var metering = (MeteringConditionViewModel)((FrameworkElement)ActiveView(manager,
                    RegionConstant.ConditionRegion)).DataContext;
                Assert(((SimpleConditionItem)metering.Cards[0].Condition.ConditionItems[0]).Start == 88,
                    "实际页面未反显保存的参数。");

                // 缺少 ID 时错误清空，随后 URI 字符串 ID 也能恢复当前页。
                Request(manager, RegionConstant.ConditionRegion, nameof(MeteringConditionView), expectSuccess: false);
                Assert(metering.Cards.Count == 0 && metering.Station is null, "缺少参数时残留旧配置。");
                Request(manager, RegionConstant.ConditionRegion, $"{nameof(MeteringConditionView)}?StationId={station.Id}");
                Assert(ReferenceEquals(metering.Station, station), "URI 工位参数未解析。");
            }
            finally
            {
                host.RootVisual = null;
                RegionManager.SetRegionManager(root, null);
                ContainerLocator.ResetContainer();
            }

            var duplicate = CreateContext();
            duplicate.Condition!.StationConditions[1].Id = duplicate.Condition.StationConditions[0].Id;
            var homeManager = System.Reflection.DispatchProxy.Create<IRegionManager, NavigationRecorder>();
            var home = new HomePageViewModel(homeManager, new OnDemandModuleLoader(null!, new ModuleCatalog()), duplicate, new BarChip.View.Services.ThemeService());
            var notifications = new StackPanel();
            HandyControl.Controls.Growl.SetToken(notifications, "HomePage");
            host.RootVisual = notifications;
            Complete(() => home.LoadedCommand.ExecuteAsync(null), notifications);
            Layout(notifications);
            Assert(home.MenuInfos!.Count > 0 && ((NavigationRecorder)(object)homeManager).Targets.Single() == nameof(OperationView),
                "无效配置仍应导航首页以显示失败与重试入口。");
            using var hardware = new HardwareService(path + "-invalid-hardware", new HardwareTestFactory());
            var operation = new OperationViewModel(duplicate, new OperationTestFactory(), hardware);
            Complete(() => operation.LoadedCommand.ExecuteAsync(null), notifications);
            Assert(!operation.IsLoading && operation.LoadError.Length > 0 && !operation.CanEdit && !operation.StartCommand.CanExecute(null),
                "无效配置没有结束骨架、报告错误或仍允许启动。");
            HandyControl.Controls.Growl.SetToken(notifications, null);
        });
    }

    private static NavigationResult Request(IRegionManager manager, string region, string view,
        NavigationParameters? parameters = null, bool expectSuccess = true)
    {
        NavigationResult? result = null;
        manager.RequestNavigate(region, view, value => result = value, parameters ?? new NavigationParameters());
        Assert(result is not null, "Prism 未完成导航。");
        if (expectSuccess)
            Assert(result!.Result == true, $"导航到 {view} 失败：{result.Error}");
        return result!;
    }

    private static void Complete(Func<Task> action, FrameworkElement root)
    {
        var task = root.Dispatcher.InvokeAsync(action).Task.Unwrap();
        var timeout = Stopwatch.StartNew();
        while (!task.IsCompleted && timeout.Elapsed < TimeSpan.FromSeconds(10))
            Layout(root);
        Assert(task.IsCompleted, "异步操作超时。");
        task.GetAwaiter().GetResult();
    }

    private static void WithParameterFile(Action<string> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"BarChip-stations-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "Param");
        try { action(path); }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".tmp");
            File.Delete(path + "-plot-types");
            File.Delete(path + "-plot-types.tmp");
            File.Delete(path + "-plot-types-stations.json");
            Directory.Delete(directory);
        }
    }
}

internal sealed class NavigationBootstrapper(AppContext context, HardwareService? hardware = null) : PrismBootstrapper
{
    public IRegionManager Manager => Container.Resolve<IRegionManager>();

    protected override void RegisterTypes(IContainerRegistry registry)
    {
        registry.RegisterInstance(context);
        registry.RegisterInstance(hardware ?? new HardwareService(Path.Combine(Path.GetTempPath(), $"BarChip-empty-hardware-{Guid.NewGuid():N}"), new HardwareConnectionFactory()));
        var config = new MapperConfiguration(cfg => cfg.AddProfile<MappingProfile>(), NullLoggerFactory.Instance);
        registry.RegisterInstance<IMapper>(config.CreateMapper());
        registry.RegisterSingleton<OnDemandModuleLoader>();
        registry.Register<IRegionNavigationContentLoader, PermissionNavigationLoader>();
    }

    protected override void ConfigureModuleCatalog(IModuleCatalog catalog)
    {
        catalog.AddModule<MainNavigationModule>(InitializationMode.OnDemand);
        catalog.AddModule<ConditionNavigationModule>(InitializationMode.OnDemand);
        catalog.AddModule<SystemNavigationModule>(InitializationMode.OnDemand);
        catalog.AddModule<FlowRuntimeModule>(InitializationMode.OnDemand);
    }

    protected override DependencyObject CreateShell() => null!;
    protected override void OnInitialized() => Container.Resolve<IModuleManager>().LoadModule(PrismModuleNames.MainNavigationModule);
}

