using System.IO;
using System.Windows;
using System.Windows.Controls;
using BarChip.View.Constant;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Prism.Ioc;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestStationAddBackground()
    {
        WithPlotFile(path =>
        {
            var context = new AppContext(path); context.InitParam.GetAwaiter().GetResult();
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var bootstrapper = new NavigationBootstrapper(context, hardware); bootstrapper.Run();
            var manager = bootstrapper.Manager;
            var root = new ContentControl();
            root.Resources.MergedDictionaries.Add(new ResourceDictionary
                { Source = new Uri("/BarChip.Language;component/Languages/zh-CN.xaml", UriKind.Relative) });
            RegionManager.SetRegionManager(root, manager); RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            var container = new HandyControl.Controls.DialogContainer { Child = root };
            var host = new Window { Content = container, Width = 1366, Height = 850,
                Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false };
            var theme = new ThemeService(path + "-theme");
            Task? pendingAdd = null;
            HandyControl.Controls.Dialog.SetToken(host, "HomePage");
            try
            {
                host.Show(); Request(manager, RegionConstant.MainRegion, nameof(TestSettingView)); PlotLayout(root);
                var settings = (TestSettingViewModel)((TestSettingView)ActiveView(manager, RegionConstant.MainRegion)).DataContext;
                Complete(() => settings.LoadedCommand.ExecuteAsync(null), root);
                settings.AddStation(new BarChip.View.Models.StationInfoBase { Description = "曲线工位" }); PlotLayout(root);
                var stationPage = (ConditionBaseViewModel)((ConditionBaseView)ActiveView(manager, RegionConstant.TestSettingContentRegion)).DataContext;
                stationPage.CurrentPage = stationPage.Items.Single(i => i.NavigateView == nameof(CurvilinearView)); PlotLayout(root);
                var plot = (CurvilinearView)ActiveView(manager, RegionConstant.ConditionRegion);
                var page = (CurvilinearViewModel)plot.DataContext;
                Complete(() => page.LoadedCommand.ExecuteAsync(null), root);
                CreatePlotDraft(page, "LIV"); CreatePlotDraft(page, "SPECTRUM"); PlotLayout(root);
                var selectedType = page.SelectedType; var selectedSeries = page.SelectedSeries;
                var lists = new[] { (ListBox)plot.FindName("TypeList"), (ListBox)plot.FindName("SeriesList") };

                foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light, ThemeMode.Dark })
                {
                    Complete(() => theme.SetThemeAsync(mode), root); PlotLayout(root);
                    var surfaces = lists.SelectMany(list => Descendants<Border>(list)
                        .Where(border => ReferenceEquals(border.TemplatedParent, list)))
                        .ToDictionary(border => border, border => border.Background?.ToString());
                    Assert(surfaces.Count >= 2, "未找到两个列表的实际背景");
                    Assert(settings.AddStationCommand.CanExecute(null), "新增工位入口不可用");
                    pendingAdd = root.Dispatcher.InvokeAsync(() => settings.AddStationCommand.ExecuteAsync(null)).Task.Unwrap();
                    Complete(() => AwaitTrial(() => Descendants<StationInfoView>(host).Any(v => v.IsVisible)), root);
                    PlotLayout(root);
                    var editor = Descendants<StationInfoView>(host).Single(v => v.IsVisible);
                    Assert(!plot.IsEnabled && editor.IsEnabled, "新增工位应禁用底层页面并保持弹窗可用");
                    StationSnapshot(host, $"station-add-background-{mode.ToString().ToLowerInvariant()}");
                    foreach (var surface in surfaces)
                        Assert(surface.Key.Background?.ToString() == surface.Value,
                            $"新增工位后列表背景变色：{surface.Value} → {surface.Key.Background}");
                    ((StationInfoViewModel)editor.DataContext).CloseCommand.Execute(null);
                    Complete(() => pendingAdd, root); PlotLayout(root);
                    Assert(plot.IsEnabled && settings.Stations!.Count == 1, "取消新增未恢复页面或创建了工位");
                    Assert(ReferenceEquals(selectedType, page.SelectedType) && ReferenceEquals(selectedSeries, page.SelectedSeries),
                        "打开弹窗改变了曲线列表选择");
                    foreach (var surface in surfaces)
                        Assert(surface.Key.Background?.ToString() == surface.Value, "关闭弹窗后列表背景未恢复");
                }

                pendingAdd = root.Dispatcher.InvokeAsync(() => settings.AddStationCommand.ExecuteAsync(null)).Task.Unwrap();
                Complete(() => AwaitTrial(() => Descendants<StationInfoView>(host).Any(v => v.IsVisible)), root);
                var newStation = Descendants<StationInfoView>(host).Single(v => v.IsVisible);
                ((StationInfoViewModel)newStation.DataContext).SureCommand.Execute(null);
                Complete(() => pendingAdd, root); PlotLayout(root);
                Assert(settings.Stations!.Count == 2 && settings.CurrentStation is not null, "确定新增工位失效");
            }
            finally
            {
                foreach (var dialog in Descendants<HandyControl.Controls.Dialog>(host).ToArray()) dialog.Close();
                if (pendingAdd is not null) Complete(() => pendingAdd, root);
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), root);
                HandyControl.Controls.Dialog.SetToken(host, null); host.Close();
                RegionManager.SetRegionManager(root, null); ContainerLocator.ResetContainer();
                File.Delete(path + "-hardware");
            }
        });
    }
}
