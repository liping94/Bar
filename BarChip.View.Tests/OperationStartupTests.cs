using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Profiles;
using BarChip.View.Services;
using BarChip.View.Uc;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Newtonsoft.Json;
using Prism.DryIoc;
using Prism.Ioc;
using Prism.Modularity;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestOperationStartup()
    {
        WithParameterFile(path =>
        {
            var condition = new ProcessCondition();
            for (var i = 0; i < 8; i++)
            {
                var station = new StationCondition { Info = new() { Index = i, Description = $"工位 {i + 1:00}" } };
                station.FlowConfiguration = BarChip.Flow.FlowConfiguration.CreateEmpty();
                station.FlowConfiguration.Nodes.Add(new() { ActionId = "builtin.osa", Name = "光谱扫描" });
                for (var point = 0; point < 4; point++) station.SpectralCondition!.ConditionItems.Add(
                    new SingleConditionWithIth { Name = $"光谱 {point + 1}", Value = 100 + point * 50 });
                condition.StationConditions.Add(station);
            }
            File.WriteAllText(path, JsonConvert.SerializeObject(condition, new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto }));
            var context = new AppContext(path);
            SeedOperationPlotTypes(context);
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var bootstrapper = new OperationBootstrapper(context, hardware);
            bootstrapper.Run();
            var manager = bootstrapper.Container.Resolve<IRegionManager>();
            var root = new ContentControl();
            RegionManager.SetRegionManager(root, manager);
            RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            var host = new Window { Content = root, Width = 1920, Height = 1080, Left = -32000, Top = -32000,
                ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
            var home = new HomePageViewModel(manager, bootstrapper.Container.Resolve<OnDemandModuleLoader>(), context, new ThemeService(path + "-theme"));
            var plotsBeforeStartup = OperationPlot.CreatedCount;
            var clock = Stopwatch.StartNew();
            OperationStartupMetrics.Begin();
            double firstFrame = 0, lastTick = 0, maxGap = 0, afterSkeletonGap = 0;
            var timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(10) };
            timer.Tick += (_, _) =>
            {
                var now = clock.Elapsed.TotalMilliseconds;
                maxGap = Math.Max(maxGap, now - lastTick);
                if (firstFrame > 0) afterSkeletonGap = Math.Max(afterSkeletonGap, now - Math.Max(lastTick, firstFrame));
                lastTick = now;
            };
            EventHandler frame = (_, _) => { if (firstFrame == 0 && root.Content is OperationView) firstFrame = clock.Elapsed.TotalMilliseconds; };
            CompositionTarget.Rendering += frame;
            timer.Start();
            try
            {
                host.Show();
                TrialTask(root, async () =>
                {
                    await home.LoadedCommand.ExecuteAsync(null);
                    await AwaitTrial(() => root.Content is OperationView);
                    var view = (OperationView)root.Content;
                    var page = (OperationViewModel)view.DataContext;
                    await AwaitTrial(() => page.IsReady || page.LoadError.Length > 0);
                    Assert(page.IsReady, page.LoadError);
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Console.WriteLine($"[STARTUP] first-frame={firstFrame:F1}ms ready={clock.Elapsed.TotalMilliseconds:F1}ms max-ui-gap={maxGap:F1}ms empty-plots={Descendants<ScottPlot.WPF.WpfPlot>(view).Count()}");
                    Console.WriteLine("[STAGES] " + string.Join(", ", OperationStartupMetrics.Snapshot().OrderBy(s => s.Value).Select(s => $"{s.Key}={s.Value:F1}ms")));
                    Console.WriteLine($"[STARTUP] after-skeleton-max-ui-gap={afterSkeletonGap:F1}ms");
                    Assert(OperationPlot.CreatedCount == plotsBeforeStartup, "空数据首屏创建了 ScottPlot。");
                    Assert(!bootstrapper.Container.IsRegistered<OperationExecutionService>() && !bootstrapper.Container.IsRegistered<FlowEditorServices>(), "首页提前加载了流程或脚本服务。");
                    Assert(OperationStartupMetrics.Snapshot()["skeleton-frame"] < OperationStartupMetrics.Snapshot()["configuration-ready"], "初始化早于骨架首帧。");
                    var bars = page.Bars.ToArray();
                    var repeat = Stopwatch.StartNew();
                    manager.Regions[RegionConstant.MainRegion].Deactivate(view);
                    Request(manager, RegionConstant.MainRegion, nameof(OperationView));
                    await page.LoadedCommand.ExecuteAsync(null);
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    Console.WriteLine($"[STARTUP] repeat-entry={repeat.Elapsed.TotalMilliseconds:F1}ms");
                    Assert(page.Bars.SequenceEqual(bars), "重复进入重建了上料盒。");
                    var firstData = clock.Elapsed.TotalMilliseconds;
                    page.Charts[0].Series = new[] { new BarChip.Flow.OperationCurveSeries("计时夹具", new[] { 1d, 2, 3 }, new[] { 4d, 5, 6 }) };
                    await AwaitTrial(() => Descendants<OperationPlot>(view).Any(p => p.PlotControl is not null));
                    Console.WriteLine($"[STARTUP] data-to-first-plot={clock.Elapsed.TotalMilliseconds - firstData:F1}ms");
                    var executionFactory = bootstrapper.Container.Resolve<IOperationExecutionFactory>();
                    var execution = await executionFactory.GetAsync();
                    Assert(ReferenceEquals(execution, await executionFactory.GetAsync()), "按需执行服务没有复用实例。");
                    var services = bootstrapper.Container.Resolve<FlowEditorServices>();
                    var actionType = typeof(BarChip.Flow.Actions.LivScanAction);
                    Assert(!ReferenceEquals(services.CreateAction(actionType), services.CreateAction(actionType)), "按需模块将 Action 错误注册为单例。");
                });
            }
            finally { timer.Stop(); CompositionTarget.Rendering -= frame; host.Close(); }
        });
    }
}

internal sealed class OperationBootstrapper(AppContext context, HardwareService hardware) : PrismBootstrapper
{
    protected override void RegisterTypes(IContainerRegistry registry)
    {
        registry.RegisterInstance(context);
        registry.RegisterInstance(hardware);
        registry.RegisterSingleton<BarChip.Hardware.Abstractions.IStationHardware, StationHardwareService>();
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
    protected override void OnInitialized() { }
}
