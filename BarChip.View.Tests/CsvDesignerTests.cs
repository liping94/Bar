using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using BarChip.View.Constant;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FileOperation.Csv;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void WithCsvFile(Action<string> run) => WithParameterFile(path =>
    {
        try { run(path); }
        finally { foreach (var suffix in new[] { "-csv-designer", "-csv-profile.json", "-csv-output.csv", "-theme" }) File.Delete(path + suffix); }
    });
    private static CsvDesignerViewModel CsvPage(string path)
    {
        var model = new CsvDesignerViewModel(new AppContext(path));
        Complete(() => model.LoadedCommand.ExecuteAsync(null), new Border());
        return model;
    }
    private static void TestCsvExportPreviewParity()
    {
        WithCsvFile(path =>
        {
            var model = CsvPage(path); var exporter = new CsvExport();
            Assert(model.HeaderText == "Id,Tester,H_a,H_b,N_a,N_b,N_a,N_b,Name,Addr,H_c,H_d,N_c,N_d,N_c,N_d", "聚合区块展开与文档不一致。");
            model.OpenConditionsCommand.Execute(null);
            model.Conditions.Single(c => c.Key == "0:a").Value = "100mA";
            model.Conditions.Single(c => c.Key == "2:a").Value = "300mA";
            model.HeaderJoinChar = "-";
            model.Fields[0].ColumnName = "编号,\"Id\"";
            var cfg = path + "-csv-profile.json"; var csv = path + "-csv-output.csv";
            File.WriteAllText(cfg, model.JsonText);
            var data = new { Id = "BAR-001", Tester = "Tester-A", Name = "Test Bar", Addr = "A-01" };
            object?[] results = [new { A = 1, B = 2, C = 21, D = 22 }, new { A = 3, B = 4, C = 23, D = 24 }, new { A = 11, B = 12, C = 31, D = 32 }];
            exporter.ExportAggregateAsync(csv, cfg, data, results, headerConditions: model.Snapshot().HeaderConditions).GetAwaiter().GetResult();
            var actual = File.ReadAllLines(csv);
            Assert(actual[0] == model.HeaderText && actual[1] == model.CsvText.Split("\r\n")[1], "预览表头或示例值与实际 CsvExport 不一致。");
            Assert(File.ReadAllBytes(csv).Take(3).SequenceEqual(new byte[] { 239, 187, 191 }), "真实导出缺少 BOM。");
            model.MoveField(model.Fields[0], 2);
            File.WriteAllText(cfg, model.JsonText);
            exporter.ExportAggregateAsync(csv, cfg, data, results, headerConditions: model.Snapshot().HeaderConditions).GetAwaiter().GetResult();
            Assert(File.ReadLines(csv).First() == model.HeaderText && model.HeaderText.StartsWith("Tester,H-a-100mA,N-a,N-a-300mA"), "跨区块移动后的预览与真实导出不一致。");
            model.ResultCountText = "0";
            Assert(model.Headings.Count == 4 && model.Headings.All(h => !h.Side), "零测试结果仍输出了测试列。");
            model.LoadExampleCommand.Execute("normal");
            File.WriteAllText(cfg, model.JsonText);
            exporter.ExportAsync(csv, cfg, [new { Id = "BAR-001", Name = "Test Bar", Result = new { Voltage = 3.3m } }]).GetAwaiter().GetResult();
            Assert(File.ReadLines(csv).First() == model.HeaderText, "普通表头预览与实际导出不一致。");
            var layout = exporter.PreviewHeaders(model.Profile());
            Assert(layout.Count == 3 && layout[2].PropertyName == "Result.Voltage" && layout[2].TestResultIndex is null, "预览布局丢失属性映射。");
        });
    }
    private static void TestCsvDesignerEditingPersistence()
    {
        WithCsvFile(path =>
        {
            var page = CsvPage(path); var original = page.HeaderText;
            Assert(!File.Exists(path + "-csv-designer"), "进入页面不应隐式保存示例。");
            page.MoveField(page.Fields[0], 3); Assert(page.HeaderText != original, "移动字段没有更新预览。");
            page.UndoCommand.Execute(null); Assert(page.HeaderText == original, "撤销未恢复字段和展开顺序。");
            page.RedoCommand.Execute(null); Assert(page.Fields[3].ColumnName == "Id", "重做未恢复移动。");
            page.LoadExampleCommand.Execute("aggregate"); page.OpenConditionsCommand.Execute(null);
            page.Conditions.Single(c => c.Key == "0:a").Value = "100mA";
            page.Fields[2].ColumnName = "电压";
            Assert(page.Notice.Contains("未匹配") && !page.HeaderText.Contains("100mA"), "改名后不能继续使用旧条件键。");
            page.IsAggregate = false; Assert(page.HasError && !page.SaveCommand.CanExecute(null) && page.PreviewData is null, "普通模式接受了测试字段。");
            page.IsAggregate = true; page.ResultCountText = "2.5";
            Assert(page.HasError, "小数测试次数被截断而非校验失败。");
            page.ResultCountText = "3"; page.Fields[0].ColumnName = ""; Assert(page.HasError, "空表头没有阻止导出。");
            page.Fields[0].ColumnName = "编号"; Complete(() => page.SaveCommand.ExecuteAsync(null), new Border());
            Assert(!page.IsDirty && File.Exists(path + "-csv-designer"), "保存命令未持久化配置。");
            var restored = CsvPage(path); Assert(restored.HeaderText == page.HeaderText && !restored.IsDirty, "重启丢失字段顺序或预览上下文。");
            var json = page.JsonText; var before = page.HeaderText;
            AssertThrows<JsonReaderException>(() => page.ImportJson("{bad")); Assert(page.HeaderText == before, "失败导入破坏当前草稿。");
            AssertThrows<InvalidOperationException>(() => page.ImportJson("{\"prefix\":[],\"items\":[{\"columnName\":\"x\",\"propertyName\":\"X\",\"side\":true}]}"));
            var exported = JObject.Parse(json); Assert(exported.Properties().Select(p => p.Name).OrderBy(n => n).SequenceEqual(new[] { "headerJoinChar", "items", "prefix", "splitChar" }), "配置 JSON 混入预览状态。");
            page.Fields[0].ColumnName = "保存失败保留草稿";
            using (var locked = new FileStream(path + "-csv-designer", FileMode.Open, FileAccess.Read, FileShare.Read)) Complete(() => page.SaveCommand.ExecuteAsync(null), new Border());
            Assert(page.IsDirty && page.Message.StartsWith("保存失败"), "保存失败清除了脏状态或缺少反馈。");
            Assert(CsvPage(path).Fields[0].ColumnName == "编号", "失败保存损坏原有配置。");
            foreach (var item in page.Fields.ToArray()) page.RemoveFieldCommand.Execute(item);
            Assert(page.HasError && page.Fields.Count == 0, "空字段配置没有阻止保存。");
            page.UndoCommand.Execute(null); Assert(page.Fields.Count == 1, "删除最后一项不可恢复。");
        });
    }
    private static void TestCsvDesignerView()
    {
        WithCsvFile(path =>
        {
            var page = CsvPage(path); var view = new CsvDesignerView { DataContext = page };
            using var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            using var host = ThemeHost(view);
            try
            {
                PlotLayout(view); CsvPreview(view, "csv-editor-dark.png");
                var list = (ListBox)view.FindName("FieldList"); var drawer = (Border)view.FindName("PreviewDrawer");
                var mode = (ComboBox)view.FindName("ModeSelector");
                Assert(Descendants<TextBlock>(mode).Any(t => t.Text == "聚合导出"), "模式下拉框没有显示用户可读标签。");
                var toggle = Descendants<ToggleButton>(mode).First();
                Assert(toggle.ActualWidth >= mode.ActualWidth - 1 && toggle.ActualHeight >= mode.ActualHeight - 1, $"下拉控件底色未铺满命中区域：{toggle.ActualWidth}×{toggle.ActualHeight} / {mode.ActualWidth}×{mode.ActualHeight}");
                toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, true); PlotLayout(view);
                Assert(mode.IsDropDownOpen && Descendants<TextBlock>((Popup)mode.Template.FindName("PART_Popup", mode)).All(t => !t.Text.StartsWith("CsvChoice")), "下拉按钮未打开选项或显示了对象类型。");
                mode.SetCurrentValue(Selector.SelectedValueProperty, false); PlotLayout(view);
                Assert(!page.IsAggregate && page.HasError, "实际模式下拉控件未更新配置或校验。");
                mode.SetCurrentValue(Selector.SelectedValueProperty, true); mode.IsDropDownOpen = false; PlotLayout(view);
                Assert(!drawer.IsVisible && list.ActualHeight > 500, "默认预览没有收起或侵占主编辑空间。");
                var input = Descendants<TextBox>(list).First(t => BindingOperations.GetBinding(t, TextBox.TextProperty)?.Path.Path == "ColumnName");
                input.SetCurrentValue(TextBox.TextProperty, "Bar 编号"); PlotLayout(view);
                Assert(page.Fields[0].ColumnName == "Bar 编号", "实际文本框没有更新 ViewModel。");
                var height = list.ActualHeight;
                ((Button)view.FindName("OpenPreviewButton")).Command.Execute(null); PlotLayout(view);
                Assert(drawer.IsVisible && list.ActualHeight == height && drawer.TranslatePoint(new Point(), view).Y < list.TranslatePoint(new Point(0, list.ActualHeight), view).Y, "抽屉必须悬浮覆盖，不应改变列表高度。");
                var preview = (CsvPreviewView)view.FindName("PreviewContent"); var table = (DataGrid)preview.FindName("PreviewTable");
                Assert(table.Columns.Count == 16 && ((CsvPreviewHeading)table.Columns[0].Header).Header == "Bar 编号", "真实预览表格表头缺失或未更新。");
                CsvPreview(view, "csv-editor-drawer.png");
                page.ToggleFullscreenCommand.Execute(null); PlotLayout(view);
                Assert(drawer.ActualWidth >= view.ActualWidth - 1 && drawer.ActualHeight >= view.ActualHeight - 5, "全屏预览未铺满工作区。");
                Assert(!((Grid)view.FindName("EditorHost")).IsEnabled, "全屏时底层编辑器仍能获得焦点。");
                CsvPreview(view, "csv-editor-fullscreen.png");
                page.CloseOverlaysCommand.Execute(null); PlotLayout(view); Assert(page.IsPreviewOpen && !page.IsPreviewFullscreen, "首次 Escape 应退出全屏并保留抽屉。");
                page.CloseOverlaysCommand.Execute(null); PlotLayout(view); Assert(!page.IsPreviewOpen && list.ActualHeight == height, "第二次 Escape 应收起抽屉。");
                page.OpenConditionsCommand.Execute(null); PlotLayout(view); CsvPreview(view, "csv-editor-conditions.png"); page.CloseOverlaysCommand.Execute(null);
                var theme = new ThemeService(path + "-theme"); Complete(() => theme.SetThemeAsync(ThemeMode.Light), view); PlotLayout(view); CsvPreview(view, "csv-editor-light.png");
                AssertColor(view.Background, "#FFFFFF", "CSV 设计器与公共参数内容区使用相同底色");
                Assert(Descendants<Border>(view).Where(b => b.IsVisible).All(b => b.BorderThickness == new Thickness(0)), "页面仍存在描边分区。");
                Assert(page.Fields[0].ColumnName == "Bar 编号", "切换主题丢失草稿。");
                page.ImportJson("{\"splitChar\":\"~\",\"items\":[{\"columnName\":\"编号\",\"propertyName\":\"Id\"}]}"); PlotLayout(view);
                Assert(page.SplitChar == "~" && page.DelimiterChoices.Any(c => c.Value == "~") && !page.HasError, "导入自定义分隔符后界面选择丢失。");
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view); PlotLayout(view, 800, 600); CsvPreview(view, "csv-editor-800.png");
                PlotLayout(view, 640, 450); Assert(((ScrollViewer)view.FindName("EditorViewport")).ScrollableWidth > 0, "小窗口不能滚动访问完整字段表。");
                Assert(errors.Messages.Count == 0, "CSV 页面绑定错误：" + string.Join("\n", errors.Messages));
            }
            finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        });
    }
    private static void TestCsvDesignerNavigation()
    {
        WithCsvFile(path =>
        {
            var context = new AppContext(path); context.InitParam.GetAwaiter().GetResult();
            var bootstrapper = new NavigationBootstrapper(context); bootstrapper.Run(); var manager = bootstrapper.Manager;
            var root = new ContentControl();
            root.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/BarChip.Language;component/Languages/zh-CN.xaml", UriKind.Relative) });
            RegionManager.SetRegionManager(root, manager); RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            using var host = new HwndSource(new HwndSourceParameters("CsvDesignerNavigation") { Width = 1366, Height = 768, PositionX = -32000, PositionY = -32000, WindowStyle = unchecked((int)0x80000000) });
            host.RootVisual = root; PlotLayout(root); Request(manager, RegionConstant.MainRegion, nameof(TestSettingView)); PlotLayout(root);
            var common = (CommonParamViewModel)((CommonParamView)ActiveView(manager, RegionConstant.TestSettingContentRegion)).DataContext;
            common.CurrentPage = common.Items.Single(i => i.NavigateView == nameof(CsvDesignerView)); PlotLayout(root);
            var view = (CsvDesignerView)ActiveView(manager, RegionConstant.CommonParameterRegion); var page = (CsvDesignerViewModel)view.DataContext;
            Complete(() => page.LoadedCommand.ExecuteAsync(null), root); PlotLayout(root);
            Assert(page.CanEdit && context.Condition!.StationConditions.Count == 0, "CSV 编辑器不能依赖工位或设备。");
            page.Fields[0].ColumnName = "跨导航草稿"; page.IsPreviewOpen = true;
            common.CurrentPage = common.Items.First(); PlotLayout(root); Assert(!page.IsPreviewOpen, "离开页面没有收起预览。");
            common.CurrentPage = common.Items.Last(); PlotLayout(root);
            Assert(ReferenceEquals(view, ActiveView(manager, RegionConstant.CommonParameterRegion)) && page.Fields[0].ColumnName == "跨导航草稿", "切换公共页签丢失 CSV 草稿。");
            CsvPreview(root, "csv-editor-navigation.png");
        });
    }
    private static void CsvPreview(FrameworkElement view, string name)
    {
        var dir = Environment.GetEnvironmentVariable("BAR_CSV_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return;
        Directory.CreateDirectory(dir); RenderOperation(view, Path.Combine(dir, name));
    }
}
