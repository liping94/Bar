using System.IO;
using System.Windows;
using System.Windows.Controls;
using BarChip.PermissionControl;
using BarChip.View.Constant;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Store;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FileOperation.Csv;
using Newtonsoft.Json.Linq;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;
internal static partial class Program
{
    private static void TestCsvTemplateEditing()
    {
        WithTemplateFiles(path =>
        {
            var context = new AppContext(path) { Condition = TemplateConditions() }; var page = TemplatePage(context);
            Assert(!File.Exists(context.CsvTemplates.FilePath), "进入模板页隐式保存。");
            var initial = page.CsvText; SelectTemplateMetrics(page);
            Assert(page.Snapshot().Columns.Count == 8 && page.Error == "", "分组指标展开失败：" + page.Error);
            page.Undo(); Assert(page.CsvText == initial, "撤销未恢复共享指标。"); page.Redo();
            var state = page.Definition; var station = state.Stations[0]; var point = state.StationSnapshots[0].SpectralPoints[0];
            var key = CsvTemplateDefinition.Key(station, point.PointId, "PeakPower");
            state.Overrides[key] = new() { Header = "客户,\"表头\"", Format = "2" };
            state.Notes.Add(new() { Label = "说明", Value = "中文,\"引号\"\r\n换行" }); page.UpdateDefinition(state.Json());
            Assert(page.Snapshot().Columns.Any(c => c.Header == "客户,\"表头\"" && c.Value.ItemKey == point.PointId), "改表头修改了身份绑定。");
            var before = page.CurrentJson; AssertThrows<Newtonsoft.Json.JsonReaderException>(() => page.ImportJson("{bad"));
            Assert(page.CurrentJson == before, "失败导入破坏模板。");
            Complete(page.SavePendingAsync, new Grid()); Assert(!page.IsDirty, "保存后仍脏。");
            Assert(TemplatePage(context).CurrentJson == page.CurrentJson, "重载丢失分组规则。");
            state = page.Definition; state.Name = "未保存草稿"; page.UpdateDefinition(state.Json());
            using (var locked = new FileStream(context.CsvTemplates.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read)) Complete(() => page.SaveCommand.ExecuteAsync(null), new Grid());
            Assert(page.IsDirty && page.Message.StartsWith("保存失败"), "保存失败丢失草稿。");
            state = page.Definition; var old = state.Stations[0]; var missing = Guid.NewGuid().ToString("D");
            state.Remap(new Dictionary<Guid, Guid> { [Guid.Parse(old)] = Guid.Parse(missing) });
            page.ImportJson(state.Json().ToString());
            Assert(page.Error.Contains("工位不存在") && !page.SaveCommand.CanExecute(null), "跨型号工位按名称错误匹配。");
            page.Undo(); Complete(() => page.ExportSampleToAsync(path + "-template-output.csv"), new Grid());
            Assert(File.ReadAllText(path + "-template-output.csv") == page.CsvText, "预览和原生导出不一致。");
            state = page.Definition; state.Overrides["common|ChipNumber"] = new() { Header = "" }; page.UpdateDefinition(state.Json());
            Assert(page.IsDirty && page.Error.Contains("表头") && !page.SaveCommand.CanExecute(null), "空表头不能作为草稿保留并阻止输出。");
        });
    }
    private sealed class TemplateFailingDraft : IModelDraft
    {
        public bool HasUnsavedChanges => false;
        public Task SavePendingAsync() => Task.CompletedTask;
        public Task ReloadForModelAsync() => throw new InvalidOperationException("Injected draft load failure");
    }
    private static void TestCsvTemplateModels()
    {
        WithTemplateFiles(path =>
        {
            var folder = Path.GetDirectoryName(path)!; var store = new TestModelStore(Path.Combine(folder, "template-models"), Path.Combine(folder, "template-legacy"));
            var source = store.InitializeAsync().GetAwaiter().GetResult(); store.SaveConditionAsync(source.Info.Id, TemplateConditions()).GetAwaiter().GetResult();
            var context = new AppContext(path, enableModels: true, modelStore: store); var page = TemplatePage(context);
            SelectTemplateMetrics(page);
            var sourceDefinition = page.Definition; var sourceStation = sourceDefinition.Stations[0];
            sourceDefinition.UseStationPrefix = false;
            sourceDefinition.ArrayStartIndex = 1;
            var sourceKey = CsvTemplateDefinition.Key(sourceStation, sourceDefinition.StationSnapshots[0].SpectralPoints[0].PointId, "PeakPower");
            sourceDefinition.Overrides[sourceKey] = new() { Header = "复制后保留的表头" };
            sourceDefinition.Orders[sourceStation] = [sourceKey]; sourceDefinition.ExcludedColumns.Add(CsvTemplateDefinition.Key(sourceStation, null, "Ith"));
            var fixedField = new CsvPublicDefinition { Label = "复制固定列", IsLiteral = true, Text = "DEV01" };
            sourceDefinition.PublicFields.Add(fixedField); sourceDefinition.Common.Add(fixedField.Id); sourceDefinition.PlaceColumn("common|" + fixedField.Id, 4);
            page.UpdateDefinition(sourceDefinition.Json()); Complete(page.SavePendingAsync, new Grid());
            var copied = store.CreateAsync("复制模板", "COPY", source.Info.Id, ModelCopyModule.TemplateCsv).GetAwaiter().GetResult();
            var template = new CsvTemplateStore(copied.CsvTemplatePath).LoadAsync().GetAwaiter().GetResult()!;
            Assert(copied.Condition.StationConditions.Count == 2 && copied.Condition.StationConditions.All(s => s.SpectralCondition!.ConditionItems.Count == 2), "复制未携带点位依赖。");
            var definition = CsvTemplateDefinition.Parse(template.Designer!);
            Assert(!definition.UseStationPrefix, "型号复制未保留前缀选项。");
            Assert(definition.ArrayStartIndex == 1, "型号复制未保留数组起始索引。");
            Assert(template.Columns[3].Header == "复制固定列" && template.Columns[3].Value.Text == "DEV01"
                && definition.ColumnOrder.All(k => !k.StartsWith(sourceStation + "|")), "复制没有保留固定内容和跨工位列顺序，或未重映射排序身份。");
            Assert(definition.Stations.All(id => copied.Condition.StationConditions.Any(s => s.Id.ToString("D") == id))
                && template.Columns.Where(c => c.Value.Source == CsvValueSource.Test).All(c => definition.Stations.Contains(c.Value.TestKey)), "分组规则与输出列没有共同重映射。");
            Assert(definition.Overrides.Keys.All(k => !k.StartsWith(sourceStation + "|")) && definition.Orders.Keys.All(k => k != sourceStation)
                && definition.ExcludedColumns.All(k => !k.StartsWith(sourceStation + "|")) && template.Columns.Any(c => c.Header == "复制后保留的表头"), "例外规则、列顺序或名称没有重映射。");
            Complete(() => context.SwitchModelAsync(copied.Info.Id), new Grid()); Assert(page.Error == "" && !page.IsDirty, "切换型号没有恢复分组模板。");
            var empty = store.CreateAsync("空白", "EMPTY", null, ModelCopyModule.None).GetAwaiter().GetResult();
            Complete(() => context.SwitchModelAsync(empty.Info.Id), new Grid()); Assert(page.HasNoStations && page.Snapshot().Columns.Count == 2, "空型号模板不可配置公共字段。");
            var draft = page.Definition; draft.Name = "未保存草稿"; page.UpdateDefinition(draft.Json()); var saved = page.CurrentJson; var previousPath = context.CsvTemplates.FilePath;
            var failing = new TemplateFailingDraft(); context.RegisterModelDraft(failing);
            try { Complete(() => context.SwitchModelAsync(copied.Info.Id), new Grid()); throw new Exception("预期切换失败"); }
            catch (InvalidOperationException ex) when (ex.Message.Contains("Injected")) { }
            Assert(context.ActiveModel!.Id == empty.Info.Id && page.CurrentJson == saved && page.IsDirty && context.CsvTemplates.FilePath == previousPath, "切换失败没有恢复分组草稿。");
            GC.KeepAlive(failing);
        });
    }
    private static void TestCsvTemplateView()
    {
        WithTemplateFiles(path =>
        {
            var conditions = TemplateConditions();
            conditions.OperationCondition.Product = "DFB-1550";
            conditions.StationConditions[0].SpectralCondition!.ConditionItems.RemoveAt(1);
            conditions.StationConditions[1].SpectralCondition!.ConditionItems.Add(new BarChip.Common.Models.SingleConditionWithIth { PointId = Guid.NewGuid(), Name = "ITH+300mA", Value = 300, IthEnable = true });
            var context = new AppContext(path) { Condition = conditions }; var page = TemplatePage(context);
            using var view = new CsvTemplateDesignerView { DataContext = page };
            var host = new Window { Content = view, Width = 1440, Height = 960, Left = -32000, Top = -32000, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
            void Pump()
            {
                host.Measure(new Size(host.Width, host.Height)); host.Arrange(new Rect(0, 0, host.Width, host.Height)); host.UpdateLayout();
                var frame = new System.Windows.Threading.DispatcherFrame();
                host.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame); host.UpdateLayout();
            }
            void Capture(string name)
            {
                Pump(); var directory = Environment.GetEnvironmentVariable("BAR_CSV_PREVIEW_DIR"); if (string.IsNullOrEmpty(directory)) return;
                Directory.CreateDirectory(directory);
                var bounds = new Rect(0, 0, view.ActualWidth, view.ActualHeight);
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)bounds.Width, (int)bounds.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                var visual = new System.Windows.Media.DrawingVisual();
                using (var drawing = visual.RenderOpen()) drawing.DrawRectangle(new System.Windows.Media.VisualBrush(view) { ViewboxUnits = System.Windows.Media.BrushMappingMode.Absolute, Viewbox = bounds, Stretch = System.Windows.Media.Stretch.Fill }, null, bounds);
                bitmap.Render(visual); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using var file = File.Create(Path.Combine(directory, name)); encoder.Save(file);
            }
            var errors = new BindingErrors(); System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            try
            {
                host.Show(); Pump();
                Assert(!Descendants<FrameworkElement>(view).Any(c => c.GetType().Name.Contains("WebView")), "模板配置仍然承载浏览器。");
                Assert(page.OutputGroups.Count == 3 && page.OutputColumns.Count == 6, "未按公共信息和工位横向展开。");
                var prefixToggle = (CheckBox)view.FindName("StationPrefixToggle");
                Assert(prefixToggle.IsChecked == true && page.PointMetrics.Single(m => m.Key == "CenterWavelength").Label == "中心波长（WL）",
                    "前缀未默认勾选或指标未显示导出名称。");
                prefixToggle.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false); Pump();
                Assert(!page.UseStationPrefix && page.OutputColumns.Any(c => c.Header == "WL0_100mA"), "前缀复选框没有更新表头。");
                Capture("csv-template-no-prefix.png"); page.Undo(); Pump(); Assert(prefixToggle.IsChecked == true, "撤销未更新前缀复选框。");
                var conditionToggle = (CheckBox)view.FindName("TestConditionToggle");
                Assert(conditionToggle.IsChecked == true && !Descendants<CheckBox>(view).Any(c => c.Content as string == "条件带单位"), "测试条件仍拆成两个开关。");
                conditionToggle.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false); Pump();
                Assert(!page.ShowCondition && page.OutputColumns.Any(c => c.Header == "H_WL0"), "条件开关未移除完整条件或丢失索引。");
                page.Undo(); Pump(); Assert(conditionToggle.IsChecked == true && page.OutputColumns.Any(c => c.Header == "H_WL0_100mA"), "撤销没有恢复含单位的测试条件。");
                var startIndexInput = (HandyControl.Controls.NumericUpDown)view.FindName("ArrayStartIndexInput");
                Assert(startIndexInput.Value == 0 && startIndexInput.Minimum == 0 && startIndexInput.DecimalPlaces == 0, "数组起始索引不是默认 0 的非负整数输入框。");
                startIndexInput.SetCurrentValue(HandyControl.Controls.NumericUpDown.ValueProperty, 1d); Pump();
                Assert(page.ArrayStartIndex == 1 && page.OutputColumns.Any(c => c.Header == "H_WL1_100mA")
                    && page.OutputColumns.Any(c => c.Header == "N_WL3_ITH+300mA"), "数字输入框未更新数组表头索引。");
                Capture("csv-template-start-index.png"); page.EndEdit(); page.Undo(); Pump();
                Assert(startIndexInput.Value == 0 && page.OutputColumns.Any(c => c.Header == "H_WL0_100mA"), "撤销未恢复数组起始索引输入框。");
                page.Redo(); Pump(); Assert(startIndexInput.Value == 1, "重做未恢复数组起始索引。"); page.Undo(); Pump();
                var metric = Descendants<CheckBox>(view).First(c => c.DataContext is CsvEditorChoice { Key: "PeakPower" } && c.IsVisible);
                metric.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true); Pump();
                Assert(page.Definition.Metrics.Contains("PeakPower") && page.OutputColumns.Count == 10, "WPF 指标选择未生成所有工位列。");
                Assert(page.OutputGroups.Select(g => g.Width).SequenceEqual(new[] { 272d, 272d, 816d }), "一工位一个点、另一工位三个点的分组宽度错误。");
                var table = (ScrollViewer)view.FindName("TableScroll");
                var sidebar = (ScrollViewer)view.FindName("SidebarScroll");
                var preview = (ScrollViewer)view.FindName("PreviewScroll");
                var sidebarPanel = (Border)view.FindName("SidebarPanel");
                var previewPanel = (Border)view.FindName("PreviewPaper");
                var editor = (Grid)view.FindName("EditorLayout");
                var toolbar = (WrapPanel)view.FindName("ActionToolbar");
                Assert(view.FindName("PageScroll") is null && sidebarPanel.Parent == previewPanel.Parent, "左右面板仍共用外层滚动容器。");
                Assert(Math.Abs(sidebarPanel.ActualHeight - editor.ActualHeight) < 1 && Math.Abs(previewPanel.ActualHeight - editor.ActualHeight) < 1
                    && view.ActualHeight - previewPanel.TranslatePoint(new Point(0, previewPanel.ActualHeight), view).Y <= 16,
                    "左右面板没有铺满剩余高度，底部仍存在面板外留白。");
                Assert(view.FindName("ActionRail") is null && toolbar.ActualHeight < 40
                    && toolbar.TranslatePoint(new Point(0, toolbar.ActualHeight), view).Y <= editor.TranslatePoint(new Point(), view).Y,
                    "操作按钮没有紧凑横排在内容区上方。");
                Assert(table.ScrollableWidth > 0 && table.ViewportWidth > 500, "预览没有水平滚动。");
                var column = page.OutputColumns[0];
                var header = Descendants<TextBox>(view).Single(t => ReferenceEquals(t.DataContext, column));
                var headerCell = (Border)((StackPanel)((DockPanel)header.Parent).Parent).Parent;
                Assert(Descendants<TextBlock>(headerCell).All(t => System.Windows.Data.BindingOperations.GetBinding(t, TextBlock.TextProperty)?.Path.Path is not "Label" and not "Condition"),
                    "表头仍显示次要说明文字。");
                var columnButton = Descendants<Button>(headerCell).Single(b => ReferenceEquals(b.Command, page.EditColumnCommand));
                ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(columnButton).GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)).Invoke(); Pump();
                Assert(page.IsColumnDrawer && ReferenceEquals(page.SelectedOutputColumn, column), "精简表头后无法打开列设置。");
                page.CloseOverlayCommand.Execute(null); Pump();
                var beforeHeader = header.Text;
                header.Focus(); header.SetCurrentValue(TextBox.TextProperty, "客户"); Pump(); header.CaretIndex = 2;
                header.SetCurrentValue(TextBox.TextProperty, "客户编号"); header.CaretIndex = 4; Pump();
                Assert(page.Snapshot().Columns[0].Header == "客户编号" && ReferenceEquals(header, Descendants<TextBox>(view).Single(t => ReferenceEquals(t.DataContext, column))) && header.CaretIndex == 4, "直接改表头重建控件或丢失光标。");
                page.EndEdit(); page.Undo(); Pump(); Assert(header.Text == beforeHeader, "连续输入没有作为一次撤销。"); page.Redo(); Pump();
                var add = (Button)view.FindName("AddPublicButton");
                ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(add).GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)).Invoke(); Pump();
                Assert(page.IsPublicOpen && !((FrameworkElement)view.FindName("ContentArea")).IsHitTestVisible, "公共属性弹窗未屏蔽底层编辑。");
                var source = Descendants<ComboBox>(view).Single(c => c.Name == "SourcePicker");
                source.IsDropDownOpen = true; Pump();
                Assert(Descendants<TextBlock>(source).All(t => !t.Text.Contains("CsvSourceChoice")), "下拉选择显示了对象类型而非来源名称。");
                source.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, page.SourceChoices.Single(s => s.Key == "CurrentHome")); Pump();
                source.IsDropDownOpen = false; Pump();
                Assert(page.PropertyChoices.Any(p => p.Path == "Product") && page.PropertyChoices.Count >= 3, "实际首页对象属性未列出。");
                var properties = Descendants<ListBox>(view).Single(c => c.Name == "PropertyPicker");
                properties.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, page.PropertyChoices.Single(p => p.Path == "Product")); Pump();
                Assert(page.PublicBinding == "CurrentHome.Product", "来源选择未绑定到真实对象属性。");
                var theme = new ThemeService(path + "-theme");
                Complete(() => theme.SetThemeAsync(ThemeMode.Light), view); Pump(); Capture("csv-template-public-picker.png");
                Assert(ReferenceEquals(view.Background, view.FindResource("AppBackgroundBrush"))
                    && ReferenceEquals(((Border)view.FindName("PreviewPaper")).Background, view.FindResource("SurfaceBrush")), "浅色页面未复用项目背景资源。");
                page.PublicName = "首页产品"; page.PublicInRows = true; page.ApplyPublicFieldCommand.Execute(null); Pump();
                Assert(!page.IsPublicOpen && page.Definition.PublicFields.Single().Path == "Product" && page.OutputColumns.Count == 11, "属性选择未保存或未生成公共列。");
                var stationId = page.Definition.Stations[0]; page.EditStationCommand.Execute(stationId); Pump();
                Assert(page.IsStationDrawer && page.DrawerPoints.Count == 1, "工位抽屉没有本工位独立的点位。");
                Assert(page.DrawerResultMetrics.Single(m => m.Key == "Ith").Label == "阈值电流（Ith）"
                    && page.DrawerPointMetrics.Single(m => m.Key == "CenterWavelength").Label == "中心波长（WL）", "工位独立指标未显示导出名称。");
                page.DrawerResultMetrics.Single(m => m.Key == "Ith").Selected = true; Pump();
                Assert(page.OutputColumns.Count == 12 && page.Definition.StationRules[stationId].Include.SequenceEqual(new[] { "Ith" }), "工位单独添加指标影响了其他工位。");
                Capture("csv-template-station-drawer.png"); page.CloseOverlayCommand.Execute(null); Pump();
                page.EditColumnCommand.Execute(page.OutputColumns.First(c => c.Metric == "PeakPower")); Pump(); page.ColumnFormat = "2"; Pump();
                Assert(page.Snapshot().Columns.First(c => c.Value.Path == "PeakPower").Value.Format == "F2", "单列格式没有进入导出模板。");
                Capture("csv-template-column-drawer.png"); page.CloseOverlayCommand.Execute(null); Pump();
                var addDataColumn = (Button)view.FindName("AddDataColumnButton");
                ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(addDataColumn).GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)).Invoke(); Pump();
                Assert(page.IsPublicOpen && page.IsLiteralSource, "新增数据列未打开固定内容配置。");
                var literalInput = Descendants<TextBox>(view).Single(t => t.Name == "LiteralValueInput");
                literalInput.SetCurrentValue(TextBox.TextProperty, "设备01"); page.PublicName = "设备编号";
                var publicPosition = Descendants<HandyControl.Controls.NumericUpDown>(view).Single(t => t.Name == "PublicColumnPositionInput");
                publicPosition.SetCurrentValue(HandyControl.Controls.NumericUpDown.ValueProperty, 5d); Pump(); Capture("csv-template-insert-column.png");
                page.ApplyPublicFieldCommand.Execute(null); Pump();
                Assert(page.OutputColumns[4].Header == "设备编号" && page.DataRows.All(r => r.Cells[4] == "设备01"), "新增数据列未按输入位置进入实际预览。");
                page.EditColumnCommand.Execute(page.OutputColumns[4]); Pump();
                var position = Descendants<HandyControl.Controls.NumericUpDown>(view).Single(t => t.Name == "ColumnPositionInput");
                position.SetCurrentValue(HandyControl.Controls.NumericUpDown.ValueProperty, 1d); Pump();
                Assert(page.OutputColumns[0].Header == "设备编号", "列位置输入框不能跨工位移动。");
                page.Undo(); Pump(); Assert(position.Value == 5 && page.OutputColumns[4].Header == "设备编号", "撤销没有更新位置输入框。");
                page.CloseOverlayCommand.Execute(null); Pump();
                Assert(page.DataRows[0].Cells.SequenceEqual(page.Preview!.Rows[page.HeaderLine]) && page.InfoRows.Count == page.Preview.HeaderRowIndex, "原生单元格未使用完整文件预览。");
                page.AddDataColumnCommand.Execute(null); Pump();
                var rowSource = Descendants<ComboBox>(view).Single(c => c.Name == "SourcePicker");
                rowSource.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, page.SourceChoices.Single(s => s.Key == "ChipSummary")); Pump();
                Assert(!page.CanPlaceAtTop && page.PublicProperty?.Label == "工位结果数", "逐 Chip 来源未显示或被当作文件公共信息。");
                Capture("csv-template-derived-column.png"); page.ApplyPublicFieldCommand.Execute(null); Pump();
                Assert(page.OutputColumns.Last().Header == "工位结果数" && page.DataRows.All(r => r.Cells.Last() == "2"), "推断列未逐 Chip 输出到指定位置。");
                Complete(page.SavePendingAsync, view); Pump(); Assert(!page.IsDirty && TemplatePage(context).CurrentJson == page.CurrentJson, "原生控件草稿未保存/恢复。");
                var before = page.CurrentJson; Capture("csv-template-light.png");
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view); Pump();
                var exportButton = Descendants<Button>(view).Single(b => ReferenceEquals(b.Command, page.ExportExampleCommand));
                Assert(!view.Resources.Contains("CsvBg") && ReferenceEquals(view.Background, view.FindResource("AppBackgroundBrush"))
                    && ((System.Windows.Media.SolidColorBrush)view.Background).Color.R < 50
                    && ReferenceEquals(exportButton.Background, view.FindResource("TitleBrush"))
                    && ReferenceEquals(exportButton.Foreground, view.FindResource("OnAccentBrush")), "深色背景或主操作未跟随项目主题。"); Capture("csv-template-dark.png");
                host.Width = 820; host.Height = 680; Pump(); Capture("csv-template-compact.png");
                Assert(table.ViewportWidth > 300 && page.CurrentJson == before, "窄窗口不可滚动或主题改变模板。");
                // Exercise both independently bounded viewports, including wheel routing over the horizontal table.
                host.Height = 420; Pump(); sidebar.ScrollToTop(); preview.ScrollToTop(); Pump();
                var toolbarPosition = toolbar.TranslatePoint(new Point(), view);
                Assert(sidebar.ScrollableHeight > 0 && preview.ScrollableHeight > 0, "短窗口中的两块面板没有各自的垂直滚动范围。");
                sidebar.ScrollToVerticalOffset(100); Pump();
                Assert(sidebar.VerticalOffset > 0 && preview.VerticalOffset == 0, "左侧滚动带动了右侧预览。");
                var sidebarOffset = sidebar.VerticalOffset;
                table.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120)
                    { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseWheelEvent }); Pump();
                Assert(preview.VerticalOffset > 0 && sidebar.VerticalOffset == sidebarOffset
                    && toolbar.TranslatePoint(new Point(), view) == toolbarPosition,
                    $"表格滚轮没有独立滚动右侧，或操作栏跟随移动。右侧={preview.VerticalOffset}，左侧={sidebar.VerticalOffset}/{sidebarOffset}，按钮={toolbar.TranslatePoint(new Point(), view)}/{toolbarPosition}，修饰键={System.Windows.Input.Keyboard.Modifiers}");
                Capture("csv-template-independent-scroll.png");
                host.Height = 680; sidebar.ScrollToTop(); preview.ScrollToTop(); Pump();
                page.AddPublicFieldCommand.Execute(null); Pump(); Capture("csv-template-compact-picker.png");
                Assert(Descendants<ComboBox>(view).Single(c => c.Name == "SourcePicker").ActualWidth > 200, "窄窗口公共字段选择器被挤压。");
                page.CloseOverlayCommand.Execute(null); Pump();
                table.ScrollToRightEnd(); Pump(); Assert(table.HorizontalOffset > 0, "水平滚动无法到达后面的工位列。");
                Capture("csv-template-compact-scrolled.png");
                Assert(errors.Messages.Count == 0, "WPF 绑定错误：" + string.Join("\n", errors.Messages));
            }
            finally { System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); host.Close(); }
        });
    }
    private static void TestCsvTemplateNavigation()
    {
        WithTemplateFiles(path =>
        {
            var context = new AppContext(path) { Condition = TemplateConditions() }; context.InitParam.GetAwaiter().GetResult();
            var bootstrapper = new NavigationBootstrapper(context); bootstrapper.Run(); var manager = bootstrapper.Manager;
            var root = new ContentControl(); RegionManager.SetRegionManager(root, manager); RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            using var host = ThemeHost(root); PlotLayout(root); Request(manager, RegionConstant.MainRegion, nameof(TestSettingView)); PlotLayout(root);
            var settings = (TestSettingViewModel)((TestSettingView)ActiveView(manager, RegionConstant.MainRegion)).DataContext;
            Complete(() => settings.LoadedCommand.ExecuteAsync(null), root); settings.CurrentStation = null; PlotLayout(root);
            var common = (CommonParamViewModel)((CommonParamView)ActiveView(manager, RegionConstant.TestSettingContentRegion)).DataContext;
            Assert(common.Items.Select(p => p.NavigateView).SequenceEqual(new[] { nameof(CsvTemplateDesignerView) }), "旧 CSV 页签仍在目录中。");
            common.CurrentPage = common.Items.Single(p => p.NavigateView == nameof(CsvTemplateDesignerView)); PlotLayout(root);
            var view = (CsvTemplateDesignerView)ActiveView(manager, RegionConstant.CommonParameterRegion); var page = (CsvTemplateDesignerViewModel)view.DataContext;
            Complete(() => page.LoadedCommand.ExecuteAsync(null), root); var state = page.Definition; state.Name = "跨页签草稿"; page.UpdateDefinition(state.Json());
            settings.CurrentStation = context.Condition.StationConditions[0]; PlotLayout(root);
            settings.CurrentStation = null; PlotLayout(root);
            Assert(ReferenceEquals(view, ActiveView(manager, RegionConstant.CommonParameterRegion)) && page.Definition.Name == "跨页签草稿", "返回页签丢失分组草稿。");
            var session = PermissionTestSession.Active; session.Grant("curves-only", "Test.Parameters.Curves"); AccountInfo.Instance.User = session.User("curves-user", "curves-only"); PlotLayout(root);
            Assert(!page.CanEdit && ActiveView(manager, RegionConstant.TestSettingContentRegion) is not CommonParamView, "撤销权限后编辑器仍可用。");
            AccountInfo.Instance.User = session.Admin; view.Dispose();
        });
    }
}
