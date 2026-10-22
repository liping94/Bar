using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using BarChip.Flow;
using BarChip.Flow.Actions;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FlowEngine;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestFlowBoundaryView()
    {
        FlowResources();
        WithParameterFile(path =>
        {
            var context = new AppContext(path) { Condition = CreateContext().Condition };
            var services = new FlowEditorServices(new ActionCatalog(typeof(DelayAction).Assembly), new CSharpScriptService(),
                type => (IFlowAction)Activator.CreateInstance(type)!);
            var page = new FlowConfigurationViewModel(context, services);
            var station = context.Condition!.StationConditions[0]; NavigatePage(page, station.Id);
            var middle = TrialGraph(page, "builtin.log").Single();
            var start = page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.Start);
            var end = page.Nodes.Single(n => n.Model.Kind == FlowNodeKind.End);
            Assert(start.Descriptor?.ActionType == typeof(StartAction) && end.Descriptor?.ActionType == typeof(EndAction)
                && page.Actions.All(a => !a.Descriptor.IsBoundary)
                && page.AddAction(services.Catalog.Find(StartAction.Id)!, new Point()) is null, "默认边界没有绑定独立 Action 或允许重复添加。");
            var view = new FlowConfigurationView { DataContext = page };
            var window = new Window { Content = view, Width = 1100, Height = 750, Left = -32000, Top = -32000,
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
            try
            {
                window.Show(); page.SelectedNode = start; PumpFlowTask(Task.Delay(250), view);
                var name = Descendants<TextBox>(view).Single(t => t.Name == "NodeName");
                name.SetCurrentValue(TextBox.TextProperty, "开始准备");
                Assert(name.IsEnabled && start.Name == "开始准备" && !page.DeleteCommand.CanExecute(null), "开始名称不可编辑或允许删除边界。");
                var choice = Descendants<ComboBox>(view).Single(c => c.Name == "BoundaryActionSelector");
                choice.SetCurrentValue(Selector.SelectedValueProperty, "builtin.log"); Layout(window);
                var parameter = start.Parameters.Single(p => p.Descriptor.Key == "Message");
                var input = Descendants<TextBox>(view).Single(t => ReferenceEquals(t.DataContext, parameter)
                    && BindingOperations.GetBinding(t, TextBox.TextProperty)?.Path.Path == "Value");
                input.SetCurrentValue(TextBox.TextProperty, "开始处理已执行");
                Assert(start.Model.ActionId == "builtin.log" && start.Model.Parameters["Message"] == "开始处理已执行",
                    "开始 Action 选择或参数输入没有写回模型。");
                var changed = 0; context.StationConfigurationChanged += (_, _) => changed++;
                page.SelectedNode = end; end.Name = "结束收尾"; end.Mode = FlowExecutionMode.Script;
                Assert(page.ApplyScript(station.Id, end.Model.Id, "Context.Log(\"结束处理已执行\");") && changed > 0,
                    "结束脚本未写回或没有通知未保存状态。");
                PumpFlowTask(Task.Delay(250), view);
                Assert(Descendants<Button>(view).Any(b => b.Name == "EditScriptButton" && b.IsVisible)
                    && !page.DeleteCommand.CanExecute(null) && !start.HasInput && !end.HasOutput,
                    "边界节点无法编辑脚本或破坏了连线限制。");
                TrialTask(view, page.RunAsync);
                Assert(page.RunSummary.Contains("完成") && page.RunSteps.Select(s => s.NodeId)
                    .SequenceEqual(new[] { start.Model.Id, middle.Model.Id, end.Model.Id })
                    && page.RunSteps.All(s => s.State == FlowNodeRunState.Completed)
                    && start.RunState == FlowNodeRunState.Completed && end.RunState == FlowNodeRunState.Completed
                    && page.RunLogs.Count(l => l.Message == "开始处理已执行") == 1
                    && page.RunLogs.Count(l => l.Message == "结束处理已执行") == 1, "边界未按顺序执行、没有状态或重复执行。");
                SaveFlowPreview(view, "flow-boundary-end.png");
                page.SelectedNode = start; Layout(window); SaveFlowPreview(view, "flow-boundary-start.png");
                Assert(context.SaveAsync().GetAwaiter().GetResult(), "边界配置保存失败。");
                var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
                var reopened = new FlowConfigurationViewModel(restored, services); NavigatePage(reopened, station.Id);
                var savedStart = reopened.Nodes.Single(n => n.Model.Kind == FlowNodeKind.Start);
                var savedEnd = reopened.Nodes.Single(n => n.Model.Kind == FlowNodeKind.End);
                Assert(savedStart.Name == "开始准备" && savedStart.Descriptor?.Id == "builtin.log"
                    && savedStart.Parameters.Single(p => p.Descriptor.Key == "Message").Value == "开始处理已执行"
                    && savedEnd.Mode == FlowExecutionMode.Script && savedEnd.Script.Contains("结束处理已执行"),
                    "保存恢复丢失边界名称、Action、参数或脚本。");
                NavigatePage(reopened, restored.Condition!.StationConditions[1].Id);
                Assert(reopened.Nodes.All(n => n.Descriptor?.IsBoundary == true && n.Script == ""), "默认边界处理串用其他工位。");
                savedStart.BoundaryActionId = "missing.boundary";
                Assert(savedStart.IsMissing && savedStart.Description.Contains("missing.boundary"), "边界 Action 缺失未提示。");
                start.BoundaryActionId = "";
                Assert(start.Descriptor?.ActionType == typeof(StartAction) && start.Parameters.Count == 0 && start.SupportsScript,
                    "清除自定义绑定后未恢复默认开始 Action。");
            }
            finally { window.Close(); }
        });
    }
}
