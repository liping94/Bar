using FlowEngine;
using BarChip.Flow.Actions;

namespace BarChip.Flow.Tests;

internal static partial class Program
{
    private sealed class BoundaryProgress : IProgress<FlowNodeRunProgress>
    {
        public List<FlowNodeRunProgress> Items { get; } = new();
        public void Report(FlowNodeRunProgress value) => Items.Add(value);
    }

    private static async Task TestBoundaryExecution()
    {
        var builder = new FlowDefinitionBuilder(Catalog, Scripts);
        var graph = Graph("test.count");
        var resolved = new List<Type>();
        var defaults = builder.BuildStation(graph, "默认开始结束", type => { resolved.Add(type); return CreateNativeAction(type); });
        Assert(resolved.SequenceEqual(new[] { typeof(StartAction), typeof(CountingAction), typeof(EndAction) })
            && (await Run(defaults)).State == FlowExecutionState.Completed, "默认开始结束没有解析和执行独立 Action。");
        graph.Nodes[0].ActionId = graph.Nodes[^1].ActionId = "";
        var legacyProgress = new BoundaryProgress();
        var legacy = builder.BuildStation(graph, "旧配置", CreateNativeAction, progress: legacyProgress);
        Assert((await Run(legacy)).State == FlowExecutionState.Completed && legacy.Actions.Count == 3
            && legacyProgress.Items.Where(p => p.State == FlowNodeRunState.Completed).Select(p => p.NodeId).SequenceEqual(graph.Nodes.Select(n => n.Id))
            && graph.Nodes[0].ActionId == "" && graph.Nodes[^1].ActionId == "", "旧配置没有自动使用默认开始结束，或读取时修改了原模型。");
        var counts = new[] { "2", "3", "5" };
        for (var i = 0; i < graph.Nodes.Count; i++)
        {
            graph.Nodes[i].ActionId = "test.count";
            graph.Nodes[i].Parameters["Count"] = counts[i];
        }
        var progress = new BoundaryProgress();
        var definition = builder.BuildStation(graph, "边界 Action", _ => new CountingAction(new Marker()), progress: progress);
        graph.Nodes[0].Parameters["Count"] = "100";
        var result = await Run(definition);
        Assert(result.State == FlowExecutionState.Completed && result.Data.Total == 10
            && result.Data.Trace.SequenceEqual(graph.Nodes.Select(n => n.Name)), "开始/中间/结束未按顺序执行，或边界参数没有快照。");
        Assert(progress.Items.Where(p => p.State == FlowNodeRunState.Completed).Select(p => p.NodeId)
            .SequenceEqual(graph.Nodes.Select(n => n.Id)), "边界节点未报告执行状态。");

        graph.Nodes[0].Mode = FlowExecutionMode.Script;
        graph.Nodes[0].Parameters["Count"] = "4";
        graph.Nodes[0].Script = "Context.GetData<BarChip.Flow.Tests.TestData>().Total = (int)Parameters[\"Count\"]!;";
        var nativeCalls = 0;
        result = await Run(builder.BuildStation(graph, "边界参数脚本", _ => { nativeCalls++; return new CountingAction(new Marker()); }));
        Assert(result.State == FlowExecutionState.Completed && result.Data.Total == 12 && nativeCalls == 2,
            "边界脚本没有取得已绑定 Action 的参数，或重复执行了原 Action。");

        var boundaryOnly = Graph();
        boundaryOnly.Nodes[0].Mode = boundaryOnly.Nodes[1].Mode = FlowExecutionMode.Script;
        boundaryOnly.Nodes[0].Script = "Context.GetData<BarChip.Flow.Tests.TestData>().Total = 7;";
        boundaryOnly.Nodes[1].Script = "Context.GetData<BarChip.Flow.Tests.TestData>().Total *= 2;";
        definition = builder.BuildStation(boundaryOnly, "独立脚本", _ => throw new Exception("脚本不得构建 Action"));
        boundaryOnly.Nodes[0].Script = "throw new Exception();";
        result = await Run(definition);
        Assert(result.State == FlowExecutionState.Completed && result.Data.Total == 14, "开始结束的独立脚本未执行或没有快照。");

        graph.Nodes[0].Mode = FlowExecutionMode.Script;
        graph.Nodes[0].Script = "missingBoundarySymbol();";
        var constructions = 0;
        try
        {
            builder.BuildStation(graph, "非法开始脚本", _ => { constructions++; return new CountingAction(new Marker()); });
            throw new Exception("错误的开始脚本通过编译校验。");
        }
        catch (FlowConfigurationException ex)
        { Assert(constructions == 0 && ex.Issues.Any(i => i.NodeId == graph.Nodes[0].Id), "边界脚本校验未提前阻止实例化或未定位节点。"); }
        graph.Nodes[0].Script = "";
        graph.Nodes[^1].ActionId = "missing.end";
        Assert(new FlowValidator(Catalog, Scripts).Validate(graph).Any(i => i.NodeId == graph.Nodes[^1].Id && i.Message.Contains("missing.end")),
            "结束 Action 缺失没有报告。");
        graph.Nodes[^1].ActionId = "test.count";
        graph.Nodes[^1].Parameters["Count"] = "-1";
        Assert(new FlowValidator(Catalog, Scripts).Validate(graph).Any(i => i.NodeId == graph.Nodes[^1].Id), "结束参数越界没有报告。");
    }

    private static async Task TestBoundaryFailureAndCancellation()
    {
        var builder = new FlowDefinitionBuilder(Catalog, Scripts);
        FlowConfiguration ScriptGraph()
        {
            var graph = Graph("test.count");
            for (var i = 0; i < graph.Nodes.Count; i++)
            {
                graph.Nodes[i].Mode = FlowExecutionMode.Script;
                graph.Nodes[i].Script = $"Context.GetData<BarChip.Flow.Tests.TestData>().Trace.Add(\"{i}\");";
            }
            return graph;
        }
        for (var failing = 0; failing < 3; failing++)
        {
            var graph = ScriptGraph();
            graph.Nodes[failing].Script += "throw new InvalidOperationException(\"自定义处理失败\");";
            var progress = new BoundaryProgress();
            var result = await Run(builder.BuildStation(graph, "失败顺序", _ => throw new Exception(), progress: progress));
            Assert(result.State == FlowExecutionState.Failed
                && result.Data.Trace.SequenceEqual(Enumerable.Range(0, failing + 1).Select(i => i.ToString()))
                && progress.Items.Last().NodeId == graph.Nodes[failing].Id && progress.Items.Last().State == FlowNodeRunState.Failed,
                "开始、中间或结束失败后仍执行后续节点，或失败状态定位错误。");
        }
        for (var stopping = 0; stopping < 2; stopping++)
        {
            var graph = ScriptGraph();
            graph.Nodes[stopping].Script += "Context.GetData<BarChip.Flow.Tests.TestData>().Entered.TrySetResult(true); await Task.Delay(30000, CancellationToken);";
            var data = new TestData();
            using var cancellation = new CancellationTokenSource();
            var execution = new ProcessRunner<TestData>(new ProcessDefinition("取消顺序")
                .Add(builder.BuildStation(graph, "工位", _ => throw new Exception()))).RunAsync(data, cancellation.Token);
            try { await data.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5)); }
            finally { cancellation.Cancel(); }
            var result = await execution.WaitAsync(TimeSpan.FromSeconds(5));
            Assert(result.State == FlowExecutionState.Cancelled
                && result.Data.Trace.SequenceEqual(Enumerable.Range(0, stopping + 1).Select(i => i.ToString())),
                "开始或中间节点停止后仍执行了结束处理。");
        }
    }
}
