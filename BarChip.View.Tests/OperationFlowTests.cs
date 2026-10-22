using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestOperationFlowOrder()
    {
        WithParameterFile(path =>
        {
            var services = OperationServices();
            var context = new AppContext(path) { Condition = new() };
            context.Condition.OperationCondition = new() { ChipsPerBar = 3, SlotsPerColumn = 2, MagazineColumns = 1 };
            // 配置集合顺序与工位编号相反，确认执行顺序来自配置而非名称或编号。
            context.Condition.StationConditions.Add(OperationStation(services, 1, 1, 20));
            context.Condition.StationConditions.Add(OperationStation(services, 0, 2, 60));
            foreach (var station in context.Condition.StationConditions)
            {
                station.FlowConfiguration!.Nodes[0].Script = "Context.Log(\"ROUTE:START:\" + Context.GetData<BarChip.Flow.OperationRunData>().BarName);";
                station.FlowConfiguration.Nodes[1].Script = "Context.Log(\"ROUTE:END:\" + Context.GetData<BarChip.Flow.OperationRunData>().BarName);";
            }
            using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware);
            TrialTask(new Grid(), async () =>
            {
                await page.LoadedCommand.ExecuteAsync(null);
                page.SelectAllCommand.Execute(null);
                var run = page.StartCommand.ExecuteAsync(null);
                Assert(page.Bars.All(b => b.State == OperationState.Queued && !b.CanSelect), "异步初始化前未预占 Bar");
                await AwaitTrial(() => page.RecordCount > 0);
                page.PauseCommand.Execute(null);
                page.SelectedStation = page.Stations[1];
                Assert(!page.CanSelectBars && !page.Stations.Any(s => s.StartCommand.CanExecute(null)), "依次模式允许单独启动工位或修改范围");
                await Task.Delay(180); var pausedCount = page.RecordCount; await Task.Delay(200);
                Assert(pausedCount == page.RecordCount && page.Bars[1].State == OperationState.Queued, "依次模式暂停后仍推进其它 Bar");
                page.ResumeCommand.Execute(null); await run;
                var route = page.Logs.Reverse().Where(l => l.Message.StartsWith("ROUTE:")).Select(l => $"{l.Station}:{l.Message}");
                var expected = page.Bars.SelectMany(b => page.Stations.SelectMany(s => new[]
                    { $"{s.Name}:ROUTE:START:{b.Name}", $"{s.Name}:ROUTE:END:{b.Name}" }));
                Assert(route.SequenceEqual(expected), "未按整根 Bar 的开始、全部 Chip、结束、下一工位顺序执行");
                Assert(page.CompletedBars == 2 && page.CompletedChips == 6 && page.RecordCount == 12, "依次模式统计错误");

                var draft = page.CreateSettingsDraft(); draft.Rows = "3"; await draft.SaveCommand.ExecuteAsync(null);
                Assert(draft.Result, draft.ErrorMessage);
                context.Condition.StationConditions[1].FlowConfiguration!.Nodes.Last().Script = "throw new System.InvalidOperationException(\"工位故障\");";
                page.SelectAllCommand.Execute(null); await page.StartCommand.ExecuteAsync(null);
                Assert(page.Bars[0].State == OperationState.Failed && page.Bars.Skip(1).All(b => b.State == OperationState.Idle && b.Stages.Count == 0),
                    "工位流程失败后仍推进下一根 Bar，或未释放尚未开始的队列");
                Assert(page.Bars[0].Stages[0].EndCompleted && !page.Bars[0].Stages[1].EndCompleted
                    && page.RecordCount == 15 && !page.IsBusy, "故障补执行结束处理、丢失已完成记录或未解锁");
            });
        });
    }

}
