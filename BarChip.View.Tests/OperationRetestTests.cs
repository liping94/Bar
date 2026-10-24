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
    private static void TestOperationRetest()
    {
        foreach (var mode in new[] { OperationMode.Sequential, OperationMode.Independent })
        WithParameterFile(path =>
        {
            FlowResources(); var services = OperationServices(); var root = new Grid();
            var context = new AppContext(path) { Condition = new() };
            context.Condition.OperationCondition = new() { Mode = mode, ChipsPerBar = 2, SlotsPerColumn = 2, MagazineColumns = 1 };
            context.Condition.StationConditions.Add(OperationStation(services, 0, 1, 80));
            context.Condition.StationConditions.Add(OperationStation(services, 1, 1, 80));
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            TrialTask(root, async () =>
            {
                await page.LoadedCommand.ExecuteAsync(null);
                page.SlotInput = "1"; page.SpecifySlotsCommand.Execute(null);
                Assert(!page.RetestCommand.CanExecute(null), "未测试的 Bar 不应进入复测队列。");
                await page.StartCommand.ExecuteAsync(null);
                var bar = page.Bars[0]; var station = page.Stations[0]; var other = page.Stations[1];
                var history = page.Results.ToArray();
                Assert(history.Length == 4 && bar.Stages.All(s => s.EndCompleted), page.Message);
                page.ClearSelectionCommand.Execute(null);
                Assert(!page.RetestCommand.CanExecute(null), "空范围可以复测。");
                page.SelectMagazineCommand.Execute(new MagazineSelection(new[] { bar }, MagazineSelectionMode.Replace));
                Assert(bar.IsSelected && bar.CanSelect && page.RetestCommand.CanExecute(null), "已完成 Bar 无法从料盒重新选中并复测。");
                page.ClearSelectionCommand.Execute(null); page.SpecifySlotsCommand.Execute(null);
                Assert(page.Message == "" && bar.IsSelected && !page.StartCommand.CanExecute(null), "孔位输入不能选择已测 Bar，或普通启动重复执行已完成流程。");

                // 验证错误不应清除上次结果，未开始的复测恢复原阶段。
                var end = context.Condition.StationConditions[0].FlowConfiguration!.Nodes[1]; var script = end.Script;
                end.Script = "this is not valid C#";
                if (mode == OperationMode.Independent) await station.RetestCommand.ExecuteAsync(null);
                else await page.RetestCommand.ExecuteAsync(null);
                Assert(page.RecordCount == 4 && bar.Stages.All(s => s.State == OperationState.Completed && s.EndCompleted && s.CompletedChips == 2)
                    && history.All(page.Results.Contains), "复测校验失败破坏了上次结果或阶段。");
                end.Script = script;

                if (mode == OperationMode.Independent)
                {
                    var otherRecords = bar.Chips.Select(c => c.Records[other.Id]).ToArray();
                    Assert(station.RetestCommand.CanExecute(null), "本站复测未启用。");
                    await station.RetestCommand.ExecuteAsync(null);
                    Assert(page.RecordCount == 6 && other.RecordCount == 2
                        && bar.Chips.Select(c => c.Records[other.Id]).SequenceEqual(otherRecords), "本站复测改写了其它工位的结果。");
                }
                var before = page.RecordCount;
                page.SelectedResult = history[0];
                await page.RetestCommand.ExecuteAsync(null);
                Assert(page.Message == "" && page.RecordCount == before + 4 && history.All(page.Results.Contains), "复测未执行全部工位或覆盖了历史记录。");
                Assert(bar.Stages.Count == 2 && bar.Stages.All(s => s.CompletedChips == 2 && s.EndCompleted)
                    && bar.Progress == 100 && page.CompletedChips == 2 && page.CompletedBars == 1 && page.Yield == "50.0%",
                    "复测叠加了 Chip 数、阶段、进度或良率。");
                Assert(ReferenceEquals(page.SelectedResult, history[0]) && history[0].Measurement == page.SelectedResult.Measurement,
                    "复测改变了正在查看的历史快照。");
                Assert(page.CreateCsv().Split(Environment.NewLine).Length == page.RecordCount + 1, "导出丢失复测历史。");
                Assert(page.Bars[1].Stages.Count == 0, "复测执行了范围外的 Bar。");

                // 运行中不能重复下发；中断后可再次复测，计数从零开始。
                before = page.RecordCount;
                var running = page.RetestCommand.ExecuteAsync(null);
                Assert(!page.RetestCommand.CanExecute(null) && !bar.CanSelect, "运行中仍可重复复测或修改该 Bar。");
                await AwaitTrial(() => page.RecordCount > before, 30);
                page.StopCommand.Execute(null); await running;
                Assert(!page.IsBusy && bar.Stages.Any(s => s.State == OperationState.Interrupted)
                    && page.RetestCommand.CanExecute(null), "已中断 Bar 无法再次复测。");
                await page.RetestCommand.ExecuteAsync(null);
                Assert(bar.Stages.All(s => s.State == OperationState.Completed && s.CompletedChips == 2 && s.EndCompleted)
                    && bar.Progress == 100, "中断后复测没有重置阶段计数。");

                end.Script = "throw new System.InvalidOperationException(\"复测执行故障\");";
                await page.RetestCommand.ExecuteAsync(null);
                Assert(bar.Stages[0].State == OperationState.Failed && !bar.Stages[0].EndCompleted
                    && page.RetestCommand.CanExecute(null), "故障 Bar 无法再次复测。");
                end.Script = script;
                await page.RetestCommand.ExecuteAsync(null);
                Assert(bar.Stages.All(s => s.State == OperationState.Completed && s.CompletedChips == 2 && s.EndCompleted),
                    "排除故障后复测未恢复完成状态。");

                // 真实视图入口必须绑定同一组复测命令。
                var view = new OperationView { DataContext = page };
                using var viewHost = ThemeHost(view);
                Layout(view);
                Assert(ReferenceEquals(((Button)view.FindName("RetestButton")).Command, page.RetestCommand)
                    && ReferenceEquals(((Button)view.FindName("StationRetestButton")).Command, page.SelectedStation!.RetestCommand),
                    "首页复测按钮未绑定实际命令。");
            });
            page.OnNavigatedFrom(null!);
        });
    }
}
