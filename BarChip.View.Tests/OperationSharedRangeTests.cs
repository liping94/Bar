using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using BarChip.View.Enums;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestOperationSharedRange()
    {
        WithParameterFile(path =>
        {
            FlowResources(); var services = OperationServices();
            var context = new AppContext(path) { Condition = new() };
            context.Condition.OperationCondition = new() { Mode = OperationMode.Independent, ChipsPerBar = 6, SlotsPerColumn = 4, MagazineColumns = 2 };
            for (var i = 0; i < 3; i++) context.Condition.StationConditions.Add(OperationStation(services, i, 2, 80));
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            var view = new OperationView { DataContext = page };
            var errors = new BindingErrors(); PresentationTraceSources.DataBindingSource.Listeners.Add(errors);
            var host = new Window { Content = view, Width = 1920, Height = 1080, Left = -32000, Top = -32000,
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
            void Arrange(int width = 1920, int height = 1080)
            {
                host.Width = view.Width = width; host.Height = view.Height = height;
                host.Measure(new Size(width, height)); host.Arrange(new Rect(0, 0, width, height)); host.UpdateLayout();
                var frame = new System.Windows.Threading.DispatcherFrame();
                view.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame); view.UpdateLayout();
            }
            try
            {
                host.Show();
                TrialTask(view, async () =>
                {
                    await page.LoadedCommand.ExecuteAsync(null); Arrange();
                    Assert(!Descendants<Button>(view).Any(b => b.Content is string text && text.Contains("分配"))
                        && !Descendants<ComboBox>(view).Any(b => b.Name == "AssignmentSelector"), "仍保留 Bar 分配入口");
                    Assert(!page.StartCommand.CanExecute(null) && page.Stations.All(s => !s.StartCommand.CanExecute(null)), "空范围允许启动");
                    page.SlotInput = "1,3"; page.SpecifySlotsCommand.Execute(null);
                    var selected = page.Bars.Where(b => b.IsSelected).Select(b => b.Id).ToArray();
                    Assert(page.Stations.All(s => s.PendingCount == 2 && s.StartCommand.CanExecute(null)), "同一份范围没有应用到全部工位");
                    var first = page.Stations[0].StartCommand.ExecuteAsync(null);
                    Assert(page.Bars[0].Stages[0].State == OperationState.Queued && page.Bars[0].Stages.Skip(1).All(s => s.State == OperationState.Idle)
                        && page.Stations.Skip(1).All(s => s.StartCommand.CanExecute(null)), "一个工位独占了公共 Bar 或启动了其它工位");
                    await AwaitTrial(() => page.Stations[0].RecordCount > 0);
                    page.Stations[0].PauseCommand.Execute(null); await Task.Delay(200);
                    var pausedCount = page.Stations[0].RecordCount;
                    page.SlotInput = "2"; page.SpecifySlotsCommand.Execute(null); page.ClearSelectionCommand.Execute(null);
                    Assert(!page.CanSelectBars && selected.SequenceEqual(page.Bars.Where(b => b.IsSelected).Select(b => b.Id)), "运行期间改变了公共范围");
                    page.SlotInput = "1,3";
                    var others = page.StartCommand.ExecuteAsync(null);
                    await AwaitTrial(() => page.Stations[1].RecordCount > pausedCount + 1 && page.Stations[2].RecordCount > 0);
                    page.PauseCommand.Execute(null); await Task.Delay(200);
                    Assert(page.Stations[0].RecordCount == pausedCount && page.Bars[0].Stages.All(s => s.State == OperationState.Paused), "工位独立暂停失效");
                    var bar = page.Bars[0];
                    var firstVerdicts = bar.Chips.Select(c => c.Verdict).ToArray();
                    page.SelectedStation = page.Stations[1];
                    Assert(bar.State == OperationState.Paused && bar.CompletedChips == bar.Stages[1].CompletedChips
                        && bar.CompletedChips > pausedCount && bar.Progress == 100d * bar.Stages[1].CompletedChips / bar.ChipCount,
                        "切换工位后上料盒仍显示另一工位的进度");
                    Assert(page.CompletedChips >= page.Stations[1].RecordCount && page.CompletedBars == 0 && page.YieldTitle.Contains("设备"),
                        "设备统计没有包含已测 Chip，或误将未完工的 Bar 计为完成");
                    page.SelectedStation = page.Stations[0];
                    Assert(firstVerdicts.SequenceEqual(bar.Chips.Select(c => c.Verdict)), "其它工位覆盖了本站 Chip 判定");
                    page.SelectedStation = page.Stations[1];
                    foreach (var (width, height) in new[] { (1920, 1080), (1366, 768), (1200, 680) })
                    {
                        Arrange(width, height);
                        var controls = (FrameworkElement)view.FindName("StationRunControls");
                        var details = (FrameworkElement)view.FindName("DetailsPanel");
                        Assert(controls.IsVisible && controls.TransformToAncestor(details).TransformBounds(new Rect(controls.RenderSize)).Right <= details.ActualWidth,
                            "本站控制区横向溢出");
                        Assert(Equals(controls.ToolTip, "公共范围 2 根 Bar · 本站待测 1 根"), "本站操作提示丢失公共范围和本站进度");
                        OperationPreview(view, $"operation-independent-{width}.png");
                    }
                    Arrange();
                    page.Stations[1].ResumeCommand.Execute(null); page.Stations[2].ResumeCommand.Execute(null); await others;
                    Assert(page.CompletedBars == 0 && page.CompletedChips == 12 && page.Yield == "83.3%" && page.Stations[0].State == OperationState.Paused,
                        "未完成全部工位时 Bar 状态被提前计为完成，或 Chip 统计错误");
                    foreach (var station in page.Stations.Skip(1))
                        Assert(page.Results.Where(r => r.StationId == station.Id).Select(r => r.Bar.Id).Distinct().OrderBy(id => id).SequenceEqual(selected.OrderBy(id => id)),
                            "独立工位没有执行相同的公共 Bar 范围");
                    Assert(page.Bars.Where(b => !b.IsSelected).All(b => b.Stages.Count == 0), "测试了范围外的 Bar");
                    page.Stations[0].StopCommand.Execute(null); await first;
                    Assert(bar.Stages[0].State == OperationState.Interrupted && bar.Stages.Skip(1).All(s => s.EndCompleted)
                        && page.Bars[2].Stages[0].State == OperationState.Idle, "停止清除了其它工位结果或未开始的本站任务");
                    Assert(page.Logs.Count(l => l.Message == "TEST:END") == 4, "停止补执行了结束处理");
                    page.SelectedStation = page.Stations[0];
                    Assert(page.CompletedBars == 0 && page.CompletedChips == 12 && page.Stations[0].RecordCount == pausedCount
                        && page.Stations[0].PendingCount == 1, "切换工位影响设备统计或本站进度");
                    page.InspectBarCommand.Execute(page.Bars[2]);
                    Assert(page.SelectedStation == page.Stations[0] && page.SelectedBar!.Chips.All(c => c.Verdict == "待测")
                        && page.Charts.All(c => !c.HasData), "查看未测本站时显示了其它工位数据");
                    page.InspectStageCommand.Execute(page.Bars[2].Stages[1]);
                    Assert(page.SelectedBar!.Chips[1].Verdict == "NG" && page.Charts.All(c => c.HasData), "切换 Bar 工位未恢复该站历史结果和曲线");
                    Assert(selected.SequenceEqual(page.Bars.Where(b => b.IsSelected).Select(b => b.Id)), "查看曲线改变了公共范围");
                    page.DetailTab = 0;
                    var recordCount = page.RecordCount;
                    await page.StartCommand.ExecuteAsync(null);
                    Assert(page.RecordCount == recordCount + 6 && page.Bars[2].Stages.All(s => s.EndCompleted)
                        && page.Stations.All(s => !s.StartCommand.CanExecute(null)), "未开始的本站任务无法继续，或已完成工位重复测试");
                    Assert(page.Results.GroupBy(r => (r.Bar.Id, r.ChipNumber, r.StationId)).All(g => g.Count() == 1), "同一工位重复生成相同测量记录");

                    // 一个工位故障时，另两个工位仍按同一范围完成各自流程。
                    var draft = page.CreateSettingsDraft(); draft.Rows = "5"; await draft.SaveCommand.ExecuteAsync(null);
                    Assert(draft.Result, draft.ErrorMessage);
                    var node = context.Condition.StationConditions[0].FlowConfiguration!.Nodes.Last(); var script = node.Script;
                    node.Script = "throw new System.InvalidOperationException(\"本站故障\");";
                    page.SlotInput = "1,3"; page.SpecifySlotsCommand.Execute(null); await page.StartCommand.ExecuteAsync(null);
                    Assert(page.Bars[0].Stages[0].State == OperationState.Failed && !page.Bars[0].Stages[0].EndCompleted
                        && page.Bars[2].Stages[0].State == OperationState.Idle
                        && page.Bars.Where(b => b.IsSelected).All(b => b.Stages.Skip(1).All(s => s.EndCompleted)), "故障干扰了其它独立工位流程");
                    node.Script = script;

                    // 延迟工厂共用，但停止一个等待者不能取消另一个工位的准备和结果。
                    var factory = new DeferredOperationFactory();
                    var other = new OperationViewModel(context, factory, hardware);
                    await other.LoadedCommand.ExecuteAsync(null);
                    other.SlotInput = "1"; other.SpecifySlotsCommand.Execute(null);
                    var preparing = other.Stations[0].StartCommand.ExecuteAsync(null);
                    var preparingOther = other.Stations[1].StartCommand.ExecuteAsync(null);
                    other.Stations[0].StopCommand.Execute(null); await AwaitTrial(() => preparing.IsCompleted); await preparing;
                    Assert(other.Bars[0].Stages[0].State == OperationState.Idle && other.Bars[0].Stages[1].State == OperationState.Queued,
                        "初始化停止清除了其它工位预备任务");
                    factory.Ready.SetResult(new(services)); await preparingOther;
                    Assert(other.RecordCount == 6 && other.Bars[0].Stages[1].EndCompleted && !other.Bars[0].Stages[0].EndCompleted,
                        "停止的工位产出了记录，或阻断其它工位初始化");

                    page.Settings!.Mode = OperationMode.Sequential;
                    draft = page.CreateSettingsDraft(); draft.Rows = "6"; await draft.SaveCommand.ExecuteAsync(null);
                    Assert(draft.Result, draft.ErrorMessage);
                    page.SlotInput = "1-2"; page.SpecifySlotsCommand.Execute(null);
                    var sequential = page.StartCommand.ExecuteAsync(null);
                    await AwaitTrial(() => page.Bars[0].Stages.Count == 3 && page.Bars[0].Stages[1].CompletedChips > 0);
                    page.PauseCommand.Execute(null); page.SelectedStation = page.Stations[1]; await Task.Delay(200);
                    Arrange(); OperationPreview(view, "operation-sequential-1920.png");
                    Assert(!((FrameworkElement)view.FindName("StationRunControls")).IsVisible, "依次模式显示了单工位控制");
                    page.StopCommand.Execute(null); await sequential;
                    Assert(page.Bars[0].State == OperationState.Interrupted && page.Bars[1].State == OperationState.Idle
                        && page.Bars[0].Stages[0].EndCompleted && !page.Bars[0].Stages[1].EndCompleted && !page.Bars[0].Stages[2].EndCompleted,
                        "依次模式停止后推进了下一工位或下一根 Bar");
                });
                Assert(errors.Messages.Count == 0, "独立范围视图绑定错误：" + string.Join(Environment.NewLine, errors.Messages));
            }
            finally { host.Close(); PresentationTraceSources.DataBindingSource.Listeners.Remove(errors); }
        });
    }

    private sealed class DeferredOperationFactory : IOperationExecutionFactory
    {
        public TaskCompletionSource<OperationExecutionService> Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<OperationExecutionService> GetAsync() => Ready.Task;
    }
}
