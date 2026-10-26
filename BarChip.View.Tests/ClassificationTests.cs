using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using BarChip.Common.Models;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Newtonsoft.Json;
using Prism.Ioc;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static ClassificationViewModel ClassificationPage(AppContext context, int count = 3)
    {
        var station = context.Condition!.StationConditions[0];
        for (var i = 0; i < count; i++)
            station.SpectralCondition!.ConditionItems.Add(new CustomConditionItem { Name = $"光谱点 {i + 1}", Value = 100 + 50 * i });
        var page = new ClassificationViewModel(context); NavigatePage(page, station.Id); return page;
    }

    private static void FillClassification(ClassificationRuleEditor rule, double min = 970)
    {
        for (var i = 0; i < 10; i++)
        {
            rule.Ranges[i].Min = (min + i).ToString(System.Globalization.CultureInfo.CurrentCulture);
            rule.Ranges[i].Max = (min + i + 1).ToString(System.Globalization.CultureInfo.CurrentCulture);
        }
    }

    private sealed class InvalidGrade { [Grade("无效类型")] public string Text { get; set; } = ""; }
    private sealed class EnumGrade { [Grade("枚举")] public DayOfWeek Day { get; set; } }
    private sealed class CyclicGrade { [Grade("循环")] public CyclicGrade? Child { get; set; } }

    private static int ExpectedGradePropertyCount(int points)
        => typeof(ResultItem).GetProperties().Count(p => p.PropertyType == typeof(double?) && p.IsDefined(typeof(GradeAttribute), true))
           + points * typeof(OsaPoint).GetProperties().Count(p => p.PropertyType == typeof(double?) && p.IsDefined(typeof(GradeAttribute), true));

    private static void TestClassificationMetadata()
    {
        var members = GradeMetadata.Describe(typeof(ResultItem));
        Assert(members.Count == ExpectedGradePropertyCount(1) && members.Any(m => m.MemberPath == nameof(OsaPoint.CenterWavelength))
            && members.Any(m => m.MemberPath == nameof(OsaPoint.PeakPower)), "应发现全部标记属性，包括新增的 OSA 成员。");
        AssertThrows<InvalidOperationException>(() => GradeMetadata.Describe(typeof(InvalidGrade)));
        AssertThrows<InvalidOperationException>(() => GradeMetadata.Describe(typeof(EnumGrade)));
        AssertThrows<InvalidOperationException>(() => GradeMetadata.Describe(typeof(CyclicGrade)));
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        var result = new ResultItem { Ith = 10, OsaPoints = new[]
        {
            new OsaPoint { PointId = second, CenterWavelength = 981, PeakPower = -20 },
            new OsaPoint { PointId = first, CenterWavelength = 975, PeakPower = -25 }
        }};
        var target = new GradeMetricTarget(nameof(OsaPoint.CenterWavelength), nameof(ResultItem.OsaPoints), first);
        Assert(GradeMetadata.TryRead(result, target, out var value, out _) && value == 975, "结果数组换序必须按 PointId 取值。");
        Assert(GradeMetadata.TryRead(result, new(nameof(ResultItem.Ith)), out value, out _) && value == 10, "标量取值错误。");
        Assert(!GradeMetadata.TryRead(result, target with { PointId = Guid.NewGuid() }, out _, out _), "缺少点位不能回退到数组索引。");
        result.OsaPoints[0].PointId = first;
        Assert(!GradeMetadata.TryRead(result, target, out _, out _), "重复结果身份必须报错。");
        result.OsaPoints = new[] { new OsaPoint { PointId = first } };
        Assert(!GradeMetadata.TryRead(result, target, out _, out _), "缺测值不能当成零。");
        result.OsaPoints[0].CenterWavelength = double.NaN;
        Assert(!GradeMetadata.TryRead(result, target, out _, out _), "非有限值必须报错。");
        Assert(!GradeMetadata.TryRead(result, new("Removed"), out _, out _), "未知属性必须报错。");
    }

    private static void TestClassificationPointLifecycle()
    {
        var context = CreateContext(); var page = ClassificationPage(context);
        var station = page.Station!; var points = station.SpectralCondition!.ConditionItems;
        Assert(page.GradeProperties.Count == ExpectedGradePropertyCount(3) && page.AvailableMetrics.Count == 0 && page.Rules.Count == 0, "目录应从配置点展开，初始无启用项及示例规则。");
        var point = points[0]; var id = point.PointId;
        var leaf = page.GradeProperties.First(p => p.Definition!.Target.PointId == id);
        leaf.IsEnabled = true; page.AddRuleCommand.Execute(null); var rule = page.Rules.Single();
        rule.SelectedMetric = leaf; FillClassification(rule);
        Assert(!page.HasError, page.ErrorMessage);
        points.Move(0, 2);
        Assert(rule.SelectedMetric == leaf && rule.Model.Target!.PointId == id && rule.Ranges[0].Min == "970", "点位排序改变了目标或范围。");
        Assert(leaf.PropertyPath == "OsaPoints[2].CenterWavelength", "路径应刷新索引但稳定身份不变。");
        point.Name = "校准点"; ((CustomConditionItem)point).Value = 210;
        Assert(leaf.SelectionLabel.Contains("校准点") && page.VisibleGradeNodes.Any(n => n.PropertyName.Contains("校准点"))
            && page.VisibleGradeNodes.All(n => !n.PropertyName.Contains("210")), "点位名称应同步，分档列表不应显示测试激励参数。");
        leaf.IsEnabled = false; rule.SelectedMetric = null;
        Assert(page.AvailableMetrics.Count == 0 && rule.HasMissingSelection && rule.Model.Target!.PointId == id && rule.Model.Ranges[0].Min == 970 && page.HasError, "停用属性丢失引用、范围或没有校验。");
        leaf.IsEnabled = true;
        Assert(rule.SelectedMetric == leaf && !rule.HasMissingSelection && !page.HasError, "重新启用应恢复选择。");
        points.Remove(point);
        Assert(rule.HasMissingSelection && rule.Model.Ranges[0].Min == 970, "删除配置点后应保留失效引用。");
        points.Add(new CustomConditionItem { Name = point.Name, Value = 210 });
        Assert(rule.HasMissingSelection && page.AvailableMetrics.Count == 0, "同名新点不能继承旧点身份或启用状态。");
        points.Insert(0, point);
        Assert(rule.SelectedMetric == leaf && !page.HasError, "恢复原点应恢复引用。");
        Assert(OperationExecutionService.SpectralPoints(station)[0].PointId == id, "执行快照缺失点位身份。");
        var scalar = page.GradeProperties.First(p => p.PropertyName == nameof(ResultItem.Ith)); scalar.IsEnabled = true;
        rule.SelectedMetric = scalar;
        Assert(rule.Ranges.All(r => r.Min == "" && r.Max == "") && page.HasError, "切换属性必须清空全部十档范围。");
        NavigatePage(page, context.Condition!.StationConditions[1].Id);
        Assert(page.Rules.Count == 0 && page.AvailableMetrics.Count == 0, "工位之间串用配置。");
        points.Add(new CustomConditionItem()); Assert(page.GradeProperties.Count == 8, "旧工位监听未解除。");
        NavigatePage(page, station.Id); Assert(page.Rules.Count == 1 && page.Settings!.Grades.Count == 10, "返回工位没有复用配置。");
        context.RemoveStation(station); Assert(!page.HasStation && page.Rules.Count == 0 && page.GradeProperties.Count == 0, "删除工位未清空页面。");
    }

    private static void TestClassificationPersistence()
    {
        WithParameterFile(path =>
        {
            var context = new AppContext(path) { Condition = CreateContext().Condition };
            var page = ClassificationPage(context, 1); context.InitParam.GetAwaiter().GetResult();
            var leaf = page.GradeProperties.First(p => p.Definition!.Target.PointId is not null);
            leaf.IsEnabled = true; page.AddRuleCommand.Execute(null); var rule = page.Rules.Single(); rule.SelectedMetric = leaf; FillClassification(rule);
            page.Settings!.Grades[0].Name = "优选"; page.Settings.Grades[0].Color = "#6278A9";
            Assert(context.SaveAsync().GetAwaiter().GetResult(), "统一保存失败。");
            var saved = File.ReadAllText(path);
            rule.Ranges[0].Min = "不合法";
            AssertThrows<InvalidOperationException>(() => context.SaveAsync().GetAwaiter().GetResult());
            Assert(File.ReadAllText(path) == saved && rule.Ranges[0].Min == "不合法", "非法输入不能覆盖已保存配置或吞掉输入。");
            rule.Ranges[0].Min = "9999"; AssertThrows<InvalidOperationException>(() => context.SaveAsync().GetAwaiter().GetResult());
            rule.Ranges[0].Min = "970"; leaf.IsEnabled = false;
            AssertThrows<InvalidOperationException>(() => context.SaveAsync().GetAwaiter().GetResult());
            rule.IsEnabled = false; Assert(context.SaveAsync().GetAwaiter().GetResult(), "停用规则应允许保留失效目标。");
            var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
            var settings = restored.Condition!.StationConditions[0].Classification;
            Assert(settings.Grades.Count == 10 && settings.Rules.Count == 1 && settings.Rules[0].Ranges.Count == 10, "反序列化重复追加了档位或范围。");
            Assert(settings.Grades[0].Name == "优选" && settings.Grades[0].Color == "#6278A9" && settings.Rules[0].Target == rule.Model.Target && settings.Rules[0].Ranges[0].Min == 970, "保存恢复改变了身份、名称、颜色或范围。");
            var points = restored.Condition.StationConditions[0].SpectralCondition!.ConditionItems;
            Assert(points[0].PointId == rule.Model.Target!.PointId, "点位身份没有持久化。");
            points[0].PointId = Guid.Empty; restored.Condition.NormalizeStations(); Assert(points[0].PointId != Guid.Empty, "空身份没有迁移。");
            points.Add(new CustomConditionItem { PointId = points[0].PointId });
            AssertThrows<InvalidDataException>(() => restored.Condition.NormalizeStations());
            var legacy = JsonConvert.DeserializeObject<ProcessCondition>("{\"StationConditions\":[{\"SpectralCondition\":{\"ConditionItems\":[{\"Name\":\"旧点\"}]}}]}")!;
            legacy.NormalizeStations(); var migrated = legacy.StationConditions[0];
            Assert(migrated.SpectralCondition!.ConditionItems[0].PointId != Guid.Empty && migrated.Classification.Grades.Count == 10 && migrated.Classification.Rules.Count == 0, "旧文件应迁移点位身份并生成空分档配置。");
        });
    }

    private static void ClassificationPreview(FrameworkElement view, string name)
    {
        var output = Environment.GetEnvironmentVariable("BAR_CLASSIFICATION_PREVIEW_DIR");
        if (string.IsNullOrEmpty(output)) return;
        Directory.CreateDirectory(output); RenderOperation(view, Path.Combine(output, name + ".png"));
    }

    private static void TestClassificationInteraction()
    {
        WithParameterFile(path =>
        {
            var page = ClassificationPage(CreateContext(), 1);
            var leaf = page.GradeProperties.First(p => p.Definition!.Target.PointId is not null);
            leaf.IsEnabled = true;
            page.AddRuleCommand.Execute(null);
            var view = new ClassificationView { DataContext = page };
            using var host = ThemeHost(view);
            var theme = new ThemeService(path); Complete(theme.InitializeAsync, view);
            foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
            {
                Complete(() => theme.SetThemeAsync(mode), view); PlotLayout(view, 1366, 900);
                var combo = Descendants<ComboBox>(view).Single();
                var toggle = Descendants<ToggleButton>(combo).Single();
                Assert(OwnsHit(toggle, combo.InputHitTest(new Point(10, combo.ActualHeight / 2))), "下拉框主体不能响应点击。");
                ((IToggleProvider)new ToggleButtonAutomationPeer(toggle)).Toggle(); PlotLayout(view, 1366, 900);
                Assert(combo.IsDropDownOpen, "点击下拉按钮没有展开候选项。");
                var item = (ComboBoxItem)combo.ItemContainerGenerator.ContainerFromIndex(0);
                // 点击选项内的空白区域也必须命中选项，不能穿透到 Popup。
                Assert(OwnsHit(item, item.InputHitTest(new Point(item.ActualWidth - 2, item.ActualHeight / 2))), "下拉选项空白区域无法选中。");
                var popup = (Popup)combo.Template.FindName("PART_Popup", combo);
                ClassificationPreview((FrameworkElement)popup.Child, $"options-{mode.ToString().ToLowerInvariant()}");
                var selection = new ComboBoxAutomationPeer(combo).GetChildren()
                    .Select(p => p.GetPattern(PatternInterface.SelectionItem)).OfType<ISelectionItemProvider>().Single();
                selection.Select();
                ((IExpandCollapseProvider)new ComboBoxAutomationPeer(combo)).Collapse(); PlotLayout(view, 1366, 900);
                Assert(page.Rules.Single().Model.Target == leaf.Definition!.Target, "下拉选择没有更新判断项。");

                var table = (DataGrid)view.FindName("ClassificationTable");
                table.SelectedItem = page.Rules[0]; combo.Focus(); PlotLayout(view, 1366, 900);
                var cell = Descendants<DataGridCell>(table).First(c => c.Column.DisplayIndex == 0);
                AssertColor(cell.Background, "#00FFFFFF", "选中单元格不得覆盖为系统蓝色");
                var row = Descendants<DataGridRow>(table).First();
                Assert(Equals(row.Background, view.FindResource("SurfaceAltBrush")), "判断项行没有使用独立基础底色。");

                var tree = (ListBox)view.FindName("PropertyTree");
                var check = Descendants<CheckBox>(tree).Single(c => ReferenceEquals(c.DataContext, leaf));
                var label = Descendants<StackPanel>(tree).Single(t => t.Name == "PropertyLabel" && ReferenceEquals(t.DataContext, leaf));
                var labelCenter = label.TranslatePoint(new Point(0, label.ActualHeight / 2), view).Y;
                var checkCenter = check.TranslatePoint(new Point(0, check.ActualHeight / 2), view).Y;
                Assert(Math.Abs(labelCenter - checkCenter) < 1, "左侧两行属性说明和启用框没有垂直居中。");
                var header = Descendants<DataGridColumnHeader>(table).First(h => h.Column?.DisplayIndex == 2);
                var name = Descendants<TextBox>(header).Single();
                var min = Descendants<TextBox>(table).First(t => ReferenceEquals(t.DataContext, page.Rules[0].Ranges[0]));
                Assert(OwnsHit(min, view.InputHitTest(min.TranslatePoint(new Point(min.ActualWidth / 2, min.ActualHeight / 2), view))), "范围输入框无法响应鼠标点击。");
                TypeClassificationInput(min, "970");
                Assert(min.Text == "970" && page.Rules[0].Model.Ranges[0].Min == 970, "键盘输入没有修改 Min 范围。");
                var max = Descendants<TextBox>(table).Last(t => ReferenceEquals(t.DataContext, page.Rules[0].Ranges[0]));
                TypeClassificationInput(max, "971");
                Assert(page.Rules[0].Model.Ranges[0].Max == 971, "键盘输入没有修改 Max 范围。");
                TypeClassificationInput(name, "优选");
                Assert(page.Settings!.Grades[0].Name == "优选", "键盘输入没有修改档位名称。");
                var color = Descendants<Button>(header).Single();
                var number = Descendants<TextBlock>(header).Single(t => t.Text == "01");
                Assert(number.TranslatePoint(new Point(0, number.ActualHeight), header).Y <= color.TranslatePoint(new Point(), header).Y
                    && color.TranslatePoint(new Point(0, color.ActualHeight), header).Y <= name.TranslatePoint(new Point(), header).Y
                    && Math.Abs(number.TranslatePoint(new Point(number.ActualWidth / 2, 0), header).X - color.TranslatePoint(new Point(color.ActualWidth / 2, 0), header).X) < 1,
                    "表头索引、色块和名称应按上下顺序居中排列。");
                Assert(!Equals(name.Background, header.Background), "档位名称输入框不能与表头使用同一背景。");
                Assert(!Equals(min.Background, row.Background), "范围输入框不能与整行基础底色相同。");
                Assert(!Descendants<TextBlock>(view).Any(t => t.Text.StartsWith("OsaPoints")), "界面仍显示内部属性路径。");
                Assert(Math.Abs(name.TranslatePoint(new Point(), table).X - min.TranslatePoint(new Point(), table).X) < 1
                    && Math.Abs(name.ActualWidth - min.ActualWidth) < 1, "档位表头和范围输入没有按列对齐。");
                ClassificationPreview(view, $"interaction-{mode.ToString().ToLowerInvariant()}");
            }
        });
    }

    private static bool OwnsHit(DependencyObject owner, IInputElement? hit)
    {
        for (var current = hit as DependencyObject; current is not null; current = VisualTreeHelper.GetParent(current))
            if (ReferenceEquals(owner, current)) return true;
        return false;
    }

    private static void TypeClassificationInput(TextBox input, string value)
    {
        var contentHost = (ScrollViewer)input.Template.FindName("PART_ContentHost", input);
        Assert(!contentHost.Focus(), "输入框内部滚动容器抢占了文本编辑焦点。");
        new TextBoxAutomationPeer(input).SetFocus();
        Assert(input.IsKeyboardFocused, "输入框无法获得键盘焦点。");
        input.SelectAll();
        TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, input, value));
        Assert(input.Text == value, "键盘文本输入未生效。");
    }

    private static void TestClassificationView()
    {
        WithParameterFile(path =>
        {
            var trace = PresentationTraceSources.DataBindingSource; var old = trace.Switch.Level;
            using var errors = new BindingErrors(); trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
            try
            {
                var context = CreateContext(); var page = ClassificationPage(context);
                var view = new ClassificationView { DataContext = page }; using var host = ThemeHost(view);
                var theme = new ThemeService(path); Complete(theme.InitializeAsync, view); PlotLayout(view, 1920, 900);
                ClassificationPreview(view, "empty-dark");
                var leaf = page.GradeProperties.First(p => p.Definition!.Target.PointId is not null);
                var checkbox = Descendants<CheckBox>(view).Single(c => ReferenceEquals(c.DataContext, leaf));
                checkbox.SetCurrentValue(ToggleButton.IsCheckedProperty, true); PlotLayout(view, 1920, 900);
                var add = Descendants<Button>(view).Single(b => ReferenceEquals(b.Command, page.AddRuleCommand));
                Assert(add.IsEnabled && page.AvailableMetrics.Count == 1, "勾选控件未更新候选项和添加按钮。");
                ((IInvokeProvider)new ButtonAutomationPeer(add)).Invoke(); PlotLayout(view, 1920, 900);
                var rule = page.Rules.Single(); var combo = Descendants<ComboBox>(view).Single();
                combo.SetCurrentValue(Selector.SelectedItemProperty, leaf); PlotLayout(view, 1920, 900);
                Assert(rule.Model.Target == leaf.Definition!.Target, "实际下拉框选择未回写。");
                var input = Descendants<TextBox>(view).First(t => ReferenceEquals(t.DataContext, rule.Ranges[0]));
                Assert(input.IsEnabled && !input.IsReadOnly, "范围输入未启用。");
                input.SetCurrentValue(TextBox.TextProperty, "970");
                Assert(rule.Model.Ranges[0].Min == 970, "范围编辑没有回写模型。");
                FillClassification(rule);
                var scalar = page.GradeProperties.First(p => p.PropertyName == nameof(ResultItem.Ith)); scalar.IsEnabled = true;
                combo.IsDropDownOpen = true; PlotLayout(view, 1920, 900);
                Assert(combo.Items.Count == 2 && combo.ItemContainerGenerator.ContainerFromIndex(0) is ComboBoxItem, "实际候选项没有生成。");
                var popup = (Popup)combo.Template.FindName("PART_Popup", combo);
                Assert(((FrameworkElement)popup.Child).ActualWidth >= combo.ActualWidth, "下拉浮层宽度小于输入框。");
                combo.IsDropDownOpen = false;
                leaf.IsEnabled = false; PlotLayout(view, 1920, 900);
                Assert(combo.SelectedItem is null && rule.Model.Target!.PointId == leaf.Definition.Target.PointId && rule.Model.Ranges[0].Min == 970, "过滤导致 WPF 回写 null 丢失原范围。");
                ClassificationPreview(view, "missing-reference-dark");
                leaf.IsEnabled = true; PlotLayout(view, 1920, 900); Assert(combo.SelectedItem == leaf, "恢复启用没有反显选择。");
                var nameInput = Descendants<TextBox>(view).Single(t => ReferenceEquals(t.DataContext, page.Settings!.Grades[0]));
                nameInput.SetCurrentValue(TextBox.TextProperty, "优选");
                Assert(page.Settings!.Grades[0].Name == "优选", "表头名称没有回写配置。");
                var colorButton = Descendants<Button>(view).Single(b => ReferenceEquals(b.CommandParameter, page.Settings!.Grades[0]));
                ((IInvokeProvider)new ButtonAutomationPeer(colorButton)).Invoke(); PlotLayout(view, 1920, 900);
                var picker = Descendants<Popup>(view).Single(p => p.IsOpen && !ReferenceEquals(p, popup));
                Assert(ReferenceEquals(picker.PlacementTarget, colorButton), "选色器没有定位到点击的档位色块。");
                var color = Descendants<HandyControl.Controls.ColorPicker>(picker.Child).Single();
                Assert(ReferenceEquals(color.DataContext, page), "颜色浮层没有继承 ViewModel。");
                page.ColorDraft = new SolidColorBrush(Colors.CornflowerBlue); page.ConfirmColorCommand.Execute(null);
                Assert(page.Settings.Grades[0].Color == "#FF6495ED" && !page.IsColorPickerOpen, "颜色确认未回写。");
                page.OpenColorPickerCommand.Execute(page.Settings.Grades[0]); page.ColorDraft = Brushes.Red; page.CancelColorCommand.Execute(null);
                Assert(page.Settings.Grades[0].Color == "#FF6495ED", "取消颜色选择修改了配置。");
                // 示例仅存在于测试截图；正式页面没有示例判断项或范围。
                page.AddRuleCommand.Execute(null); var second = page.Rules[1]; second.SelectedMetric = scalar; FillClassification(second, 20);
                var secondPoint = page.GradeProperties.First(p => p.Definition!.Target.PointId is not null && p.Definition.Target.PointId != leaf.Definition.Target.PointId);
                secondPoint.IsEnabled = true; page.AddRuleCommand.Execute(null); page.Rules[2].SelectedMetric = secondPoint; FillClassification(page.Rules[2], 975);
                foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
                {
                    Complete(() => theme.SetThemeAsync(mode), view);
                    foreach (var width in new[] { 1920, 1366, 1000 })
                    {
                        PlotLayout(view, width, 900);
                        var table = (DataGrid)view.FindName("ClassificationTable");
                        AssertClassificationFits(table);
                        var lastGradeName = Descendants<TextBox>(table).Single(t => ReferenceEquals(t.DataContext, page.Settings!.Grades[9]));
                        var lastNameHost = (ScrollViewer)lastGradeName.Template.FindName("PART_ContentHost", lastGradeName);
                        Assert(lastNameHost.ScrollableWidth < 1, $"默认档位名称被裁切：输入宽度={lastGradeName.ActualWidth}，内容宽度={lastNameHost.ViewportWidth}，内部间距={lastNameHost.Padding}。");
                        Assert(Descendants<TextBox>(view).All(t => t.BorderThickness == new Thickness(0)), "输入框仍有边框。");
                        Assert(Descendants<DataGridCell>(view).All(c => c.BorderThickness == new Thickness(0)), "表格仍有边框。");
                        AssertColor(input.Foreground, mode == ThemeMode.Light ? "#25282D" : "#E8E8EA", "范围文本主题色");
                        AssertColor(Descendants<TextBlock>((ListBox)view.FindName("PropertyTree")).First(t => t.Text == leaf.DisplayName).Foreground,
                            mode == ThemeMode.Light ? "#25282D" : "#E8E8EA", "属性列表主题色");
                        ClassificationPreview(view, $"{mode.ToString().ToLowerInvariant()}-{width}");
                    }
                }
                var delete = Descendants<Button>(view).First(b => ReferenceEquals(b.Command, page.RemoveRuleCommand));
                ((IInvokeProvider)new ButtonAutomationPeer(delete)).Invoke(); PlotLayout(view);
                Assert(page.Rules.Count == 2, "实际删除命令没有移除规则。");
                Assert(errors.Messages.Count == 0, string.Join("\n", errors.Messages.Take(15)));
            }
            finally { trace.Listeners.Remove(errors); trace.Switch.Level = old; }
        });
    }

    private static void AssertClassificationFits(DataGrid table)
    {
        var scroll = Descendants<ScrollViewer>(table).First();
        Assert(scroll.ScrollableWidth < 1 && table.Columns.Sum(c => c.ActualWidth) <= table.ActualWidth + 1,
            "十个档位和删除按钮应全部位于表格可视区。");
        var lastHeader = Descendants<DataGridColumnHeader>(table).Single(h => h.Column?.DisplayIndex == 11);
        Assert(lastHeader.TranslatePoint(new Point(lastHeader.ActualWidth, 0), table).X <= table.ActualWidth + 1,
            "第十档表头被裁切。");
    }

    private static void TestClassificationColorPlacement()
    {
        var context = CreateContext(); var page = ClassificationPage(context);
        var view = new ClassificationView { DataContext = page }; using var host = ThemeHost(view);
        var window = Window.GetWindow(view)!;
        var popup = (Popup)view.FindName("GradeColorPopup");
        var panel = (FrameworkElement)popup.Child;
        // Keep both native windows invisible while testing real on-screen coordinates.
        window.Opacity = 0; panel.Opacity = 0;
        var area = SystemParameters.WorkArea;
        var width = (int)Math.Min(1366, area.Width - 20); var height = (int)Math.Min(650, area.Height - 20);
        window.Left = area.Left + 10; window.Top = area.Top + 10;
        PlotLayout(view, width, height);
        var dpi = VisualTreeHelper.GetDpi(view);
        var workArea = new Rect(area.X * dpi.DpiScaleX, area.Y * dpi.DpiScaleY, area.Width * dpi.DpiScaleX, area.Height * dpi.DpiScaleY);
        Rect Bounds(FrameworkElement element) => new(element.PointToScreen(new Point()),
            element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight)));
        Button Open(int index)
        {
            var button = Descendants<Button>(view).Single(b => ReferenceEquals(b.CommandParameter, page.Settings!.Grades[index]));
            ((IInvokeProvider)new ButtonAutomationPeer(button)).Invoke(); PlotLayout(view, width, height);
            Assert(popup.IsOpen && ReferenceEquals(popup.PlacementTarget, button), "档位选色器未跟随实际点击目标。");
            var bounds = Bounds(panel);
            Assert(bounds.Left >= workArea.Left - 2 && bounds.Top >= workArea.Top - 2
                && bounds.Right <= workArea.Right + 2 && bounds.Bottom <= workArea.Bottom + 2,
                $"选色器超出屏幕可用区域：{bounds} / {workArea}。");
            return button;
        }
        foreach (var index in new[] { 0, 4, 9 })
        {
            var button = Open(index);
            Assert(Math.Abs(Bounds(panel).Top - Bounds(button).Bottom) < 3,
                "有足够下方空间时选色器没有紧贴色块下方。");
            page.CancelColorCommand.Execute(null); PlotLayout(view, width, height);
        }
        // Put the last swatch near the screen corner: native Popup must flip/clamp.
        var last = Descendants<Button>(view).Single(b => ReferenceEquals(b.CommandParameter, page.Settings!.Grades[9]));
        window.Left += (workArea.Right - Bounds(last).Right) / dpi.DpiScaleX - 20;
        window.Top += (workArea.Bottom - Bounds(last).Bottom) / dpi.DpiScaleY - 20;
        PlotLayout(view, width, height);
        last = Open(9);
        Assert(Bounds(panel).Bottom <= Bounds(last).Top + 2,
            $"下方空间不足时选色器没有向上避让：弹窗 {Bounds(panel)}，色块 {Bounds(last)}。");
        window.Left -= 10; PlotLayout(view, width, height);
        Assert(!popup.IsOpen && !page.IsColorPickerOpen, "移动窗口后选色器留在旧位置。");
        Open(0); window.Width += 10; Layout(view);
        Assert(!popup.IsOpen, "调整窗口大小后选色器留在旧位置。");
        PlotLayout(view, width, height); Open(4);
        var original = page.Settings!.Grades[4].Color; page.ColorDraft = Brushes.Red;
        NavigatePage(page, context.Condition!.StationConditions[1].Id); page.ConfirmColorCommand.Execute(null); PlotLayout(view, width, height);
        Assert(!popup.IsOpen && context.Condition.StationConditions[0].Classification.Grades[4].Color == original,
            "切换工位后仍能提交旧颜色草稿。");
        Open(0); host.RootVisual = null; Layout(view);
        Assert(!popup.IsOpen, "离开页面未关闭选色器。");
    }

    private static void TestClassificationNavigation()
    {
        WithParameterFile(path =>
        {
            var context = new AppContext(path); context.InitParam.GetAwaiter().GetResult();
            var bootstrapper = new NavigationBootstrapper(context); bootstrapper.Run(); var manager = bootstrapper.Manager;
            var root = new ContentControl(); RegionManager.SetRegionManager(root, manager); RegionManager.SetRegionName(root, RegionConstant.MainRegion);
            using var host = ThemeHost(root); var notifications = new StackPanel(); HandyControl.Controls.Growl.SetToken(notifications, "HomePage");
            try
            {
                Request(manager, RegionConstant.MainRegion, nameof(TestSettingView)); Layout(root);
                var setting = (TestSettingViewModel)((TestSettingView)ActiveView(manager, RegionConstant.MainRegion)).DataContext;
                Complete(() => setting.LoadedCommand.ExecuteAsync(null), root);
                var station = setting.AddStation(new() { Description = "分档工位" }); Layout(root);
                var container = (ConditionBaseViewModel)((ConditionBaseView)ActiveView(manager, RegionConstant.TestSettingContentRegion)).DataContext;
                container.CurrentPage = container.Items.Single(i => i.NavigateView == nameof(ClassificationView)); Layout(root);
                var view = (ClassificationView)ActiveView(manager, RegionConstant.ConditionRegion); var page = (ClassificationViewModel)view.DataContext;
                Assert(page.Station == station, "Prism 导航未注入当前工位。");
                Complete(setting.SaveParametersAsync, root); Assert(!setting.HasStationChanges, "首次保存未清除修改标记。");
                page.GradeProperties.First().IsEnabled = true; page.AddRuleCommand.Execute(null); Layout(root);
                Assert(setting.HasStationChanges, "分档修改没有通知统一保存标记。");
                var saved = File.ReadAllText(path); Complete(setting.SaveParametersAsync, root);
                Assert(setting.HasStationChanges && File.ReadAllText(path) == saved, "无效规则没有阻止统一保存。");
                page.Rules[0].SelectedMetric = page.AvailableMetrics.Single(); PlotLayout(root, 1366, 900);
                var inputs = Descendants<TextBox>(view).Where(t => ReferenceEquals(t.DataContext, page.Rules[0].Ranges[0])).ToArray();
                TypeClassificationInput(inputs[0], "20"); TypeClassificationInput(inputs[1], "21");
                Assert(page.Rules[0].Model.Ranges[0].Min == 20 && page.Rules[0].Model.Ranges[0].Max == 21, "嵌套页面中的范围输入没有回写。");
                AssertClassificationFits((DataGrid)view.FindName("ClassificationTable"));
                PlotLayout(root, 1366, 900);
                ClassificationPreview(root, "in-test-settings-1366");
                FillClassification(page.Rules[0], 20);
                Complete(setting.SaveParametersAsync, root); Assert(!setting.HasStationChanges, "有效规则不能正常保存。");
                var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
                Assert(restored.Condition!.StationConditions[0].Classification.Rules[0].Ranges[0].Min == 20, "导航配置未持久化。");
                PlotLayout(root, 1920, 1080); ClassificationPreview(root, "in-test-settings");
            }
            finally { HandyControl.Controls.Growl.SetToken(notifications, null); host.RootVisual = null; RegionManager.SetRegionManager(root, null); ContainerLocator.ResetContainer(); }
        });
    }
}
