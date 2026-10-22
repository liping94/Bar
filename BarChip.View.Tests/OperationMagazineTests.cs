using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using BarChip.View.Services;
using BarChip.View.Uc;
using BarChip.View.Uc.UcMatrix;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestOperationMagazines()
    {
        WithParameterFile(path =>
        {
            FlowResources(); var services = OperationServices();
            var context = new AppContext(path) { Condition = new() };
            context.Condition.OperationCondition = new() { MagazineColumns = 3, SlotsPerColumn = 2, ChipsPerBar = 2 };
            context.Condition.StationConditions.Add(OperationStation(services, 0, 1));
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            var view = new OperationView { DataContext = page };
            var host = new Window { Content = view, Width = 1920, Height = 1080, Left = -32000, Top = -32000,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false };
            var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            void Arrange(int width = 1920, int height = 1080)
            {
                host.Width = view.Width = width; host.Height = view.Height = height;
                host.Measure(new Size(width, height)); host.Arrange(new Rect(0, 0, width, height)); host.UpdateLayout();
                var frame = new DispatcherFrame();
                view.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame); view.UpdateLayout();
            }
            MatrixGrid Map() => Descendants<MatrixGrid>(view).Single(grid => grid.IsVisible);
            Border[] Slots(MatrixGrid map) => Descendants<Border>(map).Where(border => Equals(border.Tag, "Slot")).ToArray();
            try
            {
                host.Show();
                TrialTask(view, async () =>
                {
                    await page.LoadedCommand.ExecuteAsync(null); Arrange();
                    Assert(page.MagazineTypes.Count == 1 && page.Bars.Count == 6 && page.BoxDirection == MatrixArrangeDirection.ColumnFirst
                        && page.BoxStartCorner == MatrixStartCorner.TopLeft, "旧规格没有迁移为默认料盒。");
                    var initialId = page.SelectedMagazineType!.Id;
                    var autoTotal = page.CreateSettingsDraft(); autoTotal.Rows = ""; autoTotal.Rows = "4";
                    Assert(autoTotal.Total == "12", "清空再输入行数后总孔位未随容量更新。");
                    var expected = new[]
                    {
                        new[] { 1, 2, 3, 4, 5, 6 }, new[] { 3, 2, 1, 6, 5, 4 },
                        new[] { 4, 5, 6, 1, 2, 3 }, new[] { 6, 5, 4, 3, 2, 1 },
                        new[] { 1, 3, 5, 2, 4, 6 }, new[] { 5, 3, 1, 6, 4, 2 },
                        new[] { 2, 4, 6, 1, 3, 5 }, new[] { 6, 4, 2, 5, 3, 1 }
                    };
                    var combination = 0;
                    foreach (var direction in new[] { MatrixArrangeDirection.RowFirst, MatrixArrangeDirection.ColumnFirst })
                    foreach (var corner in Enum.GetValues<MatrixStartCorner>())
                    {
                        var draft = page.CreateSettingsDraft(); draft.Direction = direction; draft.StartCorner = corner;
                        await draft.SaveCommand.ExecuteAsync(null); Assert(draft.Result, draft.ErrorMessage); Arrange();
                        var map = Map(); var slots = Slots(map);
                        Assert(map.ActualHeight <= 96, "少量孔位被拉伸到整个面板高度。");
                        var order = slots.OrderBy(slot => Math.Round(slot.TranslatePoint(new Point(), map).Y))
                            .ThenBy(slot => slot.TranslatePoint(new Point(), map).X)
                            .Select(slot => ((OperationBarViewModel)slot.DataContext).SlotNumber);
                        Assert(order.SequenceEqual(expected[combination++]), $"{direction}/{corner} 的实际孔位顺序错误。");
                        var first = slots.Single(slot => ((OperationBarViewModel)slot.DataContext).SlotNumber == 1);
                        var center = first.TranslatePoint(new Point(first.ActualWidth / 2, first.ActualHeight / 2), map);
                        page.ClearSelectionCommand.Execute(null);
                        MagazineSelectionBehavior.ApplyGesture(map, center, center, false, ModifierKeys.None);
                        Assert(page.Bars[0].IsSelected && page.Bars.Count(bar => bar.IsSelected) == 1, "角落孔位点击与编号不一致。");
                        var a = first.TranslatePoint(new Point(1, 1), map);
                        var b = first.TranslatePoint(new Point(first.ActualWidth - 1, first.ActualHeight - 1), map);
                        MagazineSelectionBehavior.ApplyGesture(map, a, b, true, ModifierKeys.Alt);
                        Assert(!page.Bars[0].IsSelected, "变更排列后 Alt 框选未移除对应孔位。");
                        MagazineSelectionBehavior.ApplyGesture(map, a, b, true, ModifierKeys.Control);
                        Assert(page.Bars[0].IsSelected, "变更排列后 Ctrl 框选未累加对应孔位。");
                    }
                    page.NewMagazineTypeCommand.Execute(null); Arrange();
                    var added = page.MagazineDraft!; added.Name = "横排五孔"; added.Direction = MatrixArrangeDirection.RowFirst;
                    added.StartCorner = MatrixStartCorner.TopRight; added.Total = "5"; added.Rows = "2"; added.Columns = "3";
                    OperationPreview(view, "operation-magazine-editor.png");
                    await added.SaveCommand.ExecuteAsync(null); Arrange();
                    Assert(added.Result && !page.IsMagazineSettingsOpen && page.MagazineTypes.Count == 2 && page.Bars.Count == 5,
                        "新增料盒未保存并应用或浮层未关闭。");
                    var addedId = page.SelectedMagazineType!.Id;
                    Assert(Map().FillCount == 5 && Slots(Map()).Length == 5, "总孔位不足矩阵容量时仍生成了多余 Bar。");
                    page.ClearSelectionCommand.Execute(null); page.SlotInput = "6"; page.SpecifySlotsCommand.Execute(null);
                    Assert(!page.Bars.Any(bar => bar.IsSelected) && page.Message.Contains("无效"), "无效孔位可被指定。");
                    page.SlotInput = "1,1,3-5"; page.SpecifySlotsCommand.Execute(null);
                    Assert(page.Bars.Count(bar => bar.IsSelected) == 4, "指定孔号范围与总孔位不一致。");
                    var before = page.Bars.ToArray();
                    var rename = page.CreateSettingsDraft(); rename.Name = "横排五孔 A"; await rename.SaveCommand.ExecuteAsync(null);
                    Assert(rename.Result && before.SequenceEqual(page.Bars), "仅改名称却重建了当前料盒。");
                    var invalid = page.CreateSettingsDraft(); invalid.Total = "7"; await invalid.SaveCommand.ExecuteAsync(null);
                    Assert(!invalid.Result && invalid.ErrorMessage.Contains("总孔位") && before.SequenceEqual(page.Bars), "超容量修改了当前料盒。");
                    page.NewMagazineTypeCommand.Execute(null); var duplicate = page.MagazineDraft!;
                    duplicate.Name = page.SelectedMagazineType.Name; await duplicate.SaveCommand.ExecuteAsync(null);
                    Assert(!duplicate.Result && duplicate.ErrorMessage.Contains("已存在"), "重复名称被接受。");
                    duplicate.CloseCommand.Execute(null);
                    using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        var failed = page.CreateSettingsDraft(); failed.StartCorner = MatrixStartCorner.BottomLeft;
                        await failed.SaveCommand.ExecuteAsync(null);
                        Assert(!failed.Result && failed.StartCorner == MatrixStartCorner.BottomLeft
                            && page.BoxStartCorner == MatrixStartCorner.TopRight && before.SequenceEqual(page.Bars),
                            "保存失败没有保留草稿或回滚料盒。");
                        page.SelectedMagazineType = page.MagazineTypes.Single(type => type.Id == initialId);
                        await page.SwitchMagazineCommand.ExecutionTask!;
                        Assert(page.SelectedMagazineType.Id == addedId && page.MagazineError.Length > 0 && before.SequenceEqual(page.Bars),
                            "切换失败未恢复选中的料盒类型。");
                    }
                    page.SlotInput = "1"; page.SpecifySlotsCommand.Execute(null);
                    await page.StartCommand.ExecuteAsync(null); Assert(page.RecordCount == 2, page.Message);
                    var records = page.Results.ToArray();
                    var selector = Descendants<ComboBox>(view).Single(box => box.Name == "MagazineTypeSelector" && box.IsVisible);
                    selector.SelectedItem = page.MagazineTypes.Single(type => type.Id == initialId);
                    await page.SwitchMagazineCommand.ExecutionTask!; Arrange();
                    Assert(page.Bars.Count == 6 && page.SelectedMagazineType.Id == initialId && records.SequenceEqual(page.Results),
                        "实际下拉切换未更新孔位或丢失历史记录。");
                    var restored = new AppContext(path); await restored.InitParam;
                    Assert(restored.Condition!.OperationCondition.MagazineTypes.Count == 2
                        && restored.Condition.OperationCondition.SelectedMagazineTypeId == initialId,
                        "料盒类型或当前选择未持久化。");
                    page.NewMagazineTypeCommand.Execute(null);
                    var large = page.MagazineDraft!; large.Name = "大料盒"; large.Rows = "40"; large.Columns = "8"; large.Total = "5";
                    large.Direction = MatrixArrangeDirection.RowFirst; large.StartCorner = MatrixStartCorner.BottomRight;
                    await large.SaveCommand.ExecuteAsync(null); Arrange();
                    Assert(large.Result, large.ErrorMessage);
                    var scroller = Descendants<ScrollViewer>(view).Single(scroll => scroll.Name == "MagazineScroll" && scroll.IsVisible);
                    var origin = Slots(Map()).Single(slot => ((OperationBarViewModel)slot.DataContext).SlotNumber == 1);
                    var position = origin.TranslatePoint(new Point(), scroller);
                    Assert(position.X >= -1 && position.Y >= -1 && position.X + origin.ActualWidth <= scroller.ViewportWidth + 1
                        && position.Y + origin.ActualHeight <= scroller.ViewportHeight + 1, "大料盒切换后未将 01 孔滚动到可视范围。");
                    page.ClearSelectionCommand.Execute(null);
                    var empty = new Point(1, 1);
                    MagazineSelectionBehavior.ApplyGesture(Map(), empty, empty, false, ModifierKeys.None);
                    Assert(!page.Bars.Any(bar => bar.IsSelected), "空矩阵位置被选为有效孔位。");
                    await page.SwitchMagazineCommand.ExecuteAsync(page.MagazineTypes.Single(type => type.Id == initialId)); Arrange();
                    foreach (var (width, height) in new[] { (1920, 1080), (1366, 768), (1200, 680) })
                    {
                        Arrange(width, height);
                        if (width < 1440) { page.DockTab = 2; Arrange(width, height); }
                        var map = Map();
                        Assert(map.ActualWidth > 0 && ((FrameworkElement)view.Content).ActualWidth <= width, "料盒布局横向溢出。");
                        OperationPreview(view, $"operation-magazine-{width}.png");
                        var area = (Grid)view.FindName("WorkArea");
                        var bounds = area.TransformToAncestor(view).TransformBounds(new Rect(area.RenderSize));
                        page.OpenSettingsCommand.Execute(null); Arrange(width, height);
                        var editor = Descendants<OperationSettingsView>(view).Single();
                        var editorBounds = editor.TransformToAncestor(view).TransformBounds(new Rect(editor.RenderSize));
                        Assert(Descendants<TextBox>(editor).SelectMany(input => Descendants<ScrollViewer>(input))
                            .All(scroll => scroll.ScrollableHeight < 1), "设置输入文字被垂直裁切。");
                        Assert(editorBounds.Right <= width && editorBounds.Bottom <= height
                            && bounds == area.TransformToAncestor(view).TransformBounds(new Rect(area.RenderSize)), "料盒浮层溢出或改变工作区尺寸。");
                        OperationPreview(view, $"operation-magazine-settings-{width}.png");
                        page.CloseMagazineSettingsCommand.Execute(null); Arrange(width, height);
                    }
                    var theme = new ThemeService(path + "-theme");
                    await theme.SetThemeAsync(ThemeMode.Light);
                    page.OpenSettingsCommand.Execute(null); Arrange();
                    Assert(page.DockTab != 2 && Descendants<MatrixGrid>(view).Count(grid => grid.IsVisible) == 1,
                        "从窄屏恢复宽屏后仍重复显示底部上料盒。");
                    OperationPreview(view, "operation-magazine-settings-light.png");
                    await theme.SetThemeAsync(ThemeMode.Dark); File.Delete(path + "-theme");
                    Assert(!errors.Messages.Any(), "料盒控件绑定错误：" + string.Join("\n", errors.Messages));
                });
            }
            finally { host.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        });
    }
}
