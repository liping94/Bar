using System.Reflection;
using System.Reflection.Emit;
using BarChip.Flow.Actions;
using FlowEngine;

namespace BarChip.Flow.Tests;

internal static partial class Program
{
    private static readonly ActionCatalog Catalog = new(typeof(DelayAction).Assembly, typeof(CountingAction).Assembly);
    private static readonly CSharpScriptService Scripts = new(typeof(CountingAction).Assembly);
    private static async Task<int> Main()
    {
        var tests = new (string, Func<Task>)[]
        {
            ("扫描不实例化、继承筛选和参数元数据", TestDiscovery),
            ("重复 ID 报告冲突且不任意选取", TestDuplicateIds),
            ("参数转换、范围和枚举校验", TestParameters),
            ("连线限制、完整路径和未知 Action", TestValidation),
            ("内置 Action 工厂注入、顺序和快照隔离", TestBuiltIn),
            ("开始结束处理的 Action、脚本、参数、快照和校验", TestBoundaryExecution),
            ("开始结束处理的失败与取消顺序", TestBoundaryFailureAndCancellation),
            ("延时和日志示例完整执行", TestExamples),
            ("开发文档示例编译、参数配置及执行", TestDocumentedAction),
            ("脚本替代内置逻辑并读取参数和上下文", TestScript),
            ("编译检查无副作用并返回位置", TestCompilation),
            ("脚本异步、失败、暂停恢复和协作取消", TestScriptControl),
            ("重复节点及多物料实例隔离", TestIsolation)
        };
        var failures = 0;
        foreach (var (name, test) in tests)
        {
            try { await test(); Console.WriteLine($"[PASS] {name}"); }
            catch (Exception ex) { failures++; Console.WriteLine($"[FAIL] {name}\n{ex}"); }
        }
        Console.WriteLine($"通过 {tests.Length - failures}/{tests.Length}");
        return failures == 0 ? 0 : 1;
    }
    private static void Assert(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static IFlowAction CreateNativeAction(Type type) => type == typeof(CountingAction)
        ? new CountingAction(new Marker()) : (IFlowAction)Activator.CreateInstance(type)!;
    private static IFlowAction CreateBoundaryAction(Type type) => type == typeof(StartAction) || type == typeof(EndAction)
        ? (IFlowAction)Activator.CreateInstance(type)! : throw new Exception("脚本模式不应创建原 Action");
    private static FlowConfiguration Graph(params string[] ids)
    {
        var graph = FlowConfiguration.CreateEmpty();
        var end = graph.Nodes[1];
        graph.Nodes.RemoveAt(1);
        foreach (var id in ids) graph.Nodes.Add(Catalog.Find(id)!.CreateNode(-300, 900));
        graph.Nodes.Add(end);
        for (var i = 1; i < graph.Nodes.Count; i++) graph.Connections.Add(new() { SourceId = graph.Nodes[i - 1].Id, TargetId = graph.Nodes[i].Id });
        return graph;
    }
    private static async Task<ProcessExecutionResult<TestData>> Run(StationDefinition station, CancellationToken token = default)
        => await new ProcessRunner<TestData>(new ProcessDefinition("编辑器测试").Add(station)).RunAsync(new TestData(), token);
    private static Task TestDiscovery()
    {
        Assert(Catalog.Diagnostics.Count == 0, string.Join(";", Catalog.Diagnostics));
        Assert(CountingAction.Constructions == 0, "扫描触发了构造函数。");
        Assert(Catalog.Find("test.count")?.ActionType == typeof(CountingAction), "未发现间接继承 IFlowAction 的类型。");
        Assert(!Catalog.Actions.Any(a => a.ActionType == typeof(UnlistedAction)), "未标记类型不应展示。");
        Assert(Catalog.Find("test.count")!.Parameters.Count == 4, "应只展示带参数特性的属性。");
        return Task.CompletedTask;
    }
    private static Task TestDuplicateIds()
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("DuplicateActions"), AssemblyBuilderAccess.Run);
        var module = assembly.DefineDynamicModule("Actions");
        foreach (var name in new[] { "One", "Two" })
        {
            var type = module.DefineType(name, TypeAttributes.Public, typeof(UnlistedAction));
            type.SetCustomAttribute(new CustomAttributeBuilder(typeof(FlowActionAttribute).GetConstructor(new[] { typeof(string), typeof(string) })!, new object[] { "duplicate", name }));
            type.CreateType();
        }
        var catalog = new ActionCatalog(assembly);
        Assert(catalog.Find("duplicate") is null && catalog.Diagnostics.Single().Contains("重复"), "重复 ID 被静默覆盖。");
        return Task.CompletedTask;
    }
    private static Task TestParameters()
    {
        var descriptor = Catalog.Find("test.count")!;
        var count = descriptor.Parameters.Single(p => p.Key == "Count");
        Assert(count.TryConvert("12", out var value, out _) && value is int and 12, "数值未按实际类型转换。");
        Assert(!count.TryConvert("-1", out _, out _) && !count.TryConvert("1.5", out _, out _), "非法整数通过。");
        var enabled = descriptor.Parameters.Single(p => p.Key == "Enabled");
        Assert(enabled.TryConvert("False", out value, out _) && value is false, "布尔参数错误。");
        var level = descriptor.Parameters.Single(p => p.Key == "Level");
        Assert(!level.TryConvert("999", out _, out _) && level.TryConvert("Warning", out value, out _) && value is FlowLogLevel.Warning, "枚举参数错误。");
        return Task.CompletedTask;
    }
    private static Task TestValidation()
    {
        var validator = new FlowValidator(Catalog, Scripts);
        var graph = Graph("builtin.delay", "test.count");
        Assert(validator.Validate(graph).Count == 0, "合法流程未通过。");
        var a = graph.Nodes[1]; var b = graph.Nodes[2];
        Assert(FlowValidator.ConnectionError(graph, a.Id, a.Id) is not null, "允许自连。");
        Assert(FlowValidator.ConnectionError(graph, a.Id, b.Id) is not null, "允许重复连线。");
        Assert(FlowValidator.ConnectionError(graph, graph.Nodes[^1].Id, a.Id) is not null, "结束节点能输出。");
        graph.Connections.Clear();
        graph.Connections.Add(new() { SourceId = a.Id, TargetId = b.Id });
        Assert(FlowValidator.ConnectionError(graph, b.Id, a.Id) is not null, "允许形成环。");
        Assert(validator.Validate(graph).Count > 0, "孤立和断链节点通过校验。");
        graph = Graph("test.count"); graph.Nodes[1].ActionId = "missing.plugin";
        Assert(validator.Validate(graph).Any(i => i.NodeId == graph.Nodes[1].Id && i.Message.Contains("missing.plugin")), "未知 Action 未报告。");
        graph = Graph("builtin.delay"); graph.Nodes[1].Mode = FlowExecutionMode.Script;
        Assert(validator.Validate(graph).Any(i => i.Message.Contains("不支持脚本")), "不支持脚本的节点可以执行脚本。");
        graph = Graph("test.count"); graph.Nodes.Add(Catalog.Find("builtin.log")!.CreateNode(0, 0));
        Assert(validator.Validate(graph).Any(i => i.NodeId == graph.Nodes[^1].Id), "未连接的 Action 未报告。");
        return Task.CompletedTask;
    }
    private static async Task TestBuiltIn()
    {
        var graph = Graph("test.count", "test.count");
        graph.Nodes[1].Parameters["Count"] = "2"; graph.Nodes[1].Name = "第一步";
        graph.Nodes[2].Parameters["Count"] = "3"; graph.Nodes[2].Name = "第二步";
        graph.Nodes.Reverse(); // 文件顺序和坐标均不能决定执行顺序。
        var built = new FlowDefinitionBuilder(Catalog, Scripts).BuildStation(graph, "工位", CreateNativeAction);
        graph.Nodes.Single(n => n.Name == "第一步").Parameters["Count"] = "100";
        var result = await Run(built);
        Assert(result.State == FlowExecutionState.Completed && result.Data.Total == 5, "参数未快照或工厂注入失败。");
        Assert(result.Data.Trace.SequenceEqual(new[] { "第一步", "第二步" }), "未按连线顺序执行。");
    }
    private static async Task TestExamples()
    {
        var graph = Graph("builtin.delay", "builtin.log");
        graph.Nodes[1].Parameters["Milliseconds"] = "1";
        graph.Nodes[2].Parameters["Message"] = "示例链路完成";
        graph.Nodes[2].Parameters["Level"] = "Warning";
        var station = new FlowDefinitionBuilder(Catalog, Scripts).BuildStation(graph, "示例工位",
            type => (IFlowAction)Activator.CreateInstance(type)!);
        var logger = new RecordingLogger();
        var runner = new ProcessRunner<TestData>(new ProcessDefinition("示例").Add(station), logger);
        var result = await runner.RunAsync(new TestData());
        Assert(result.State == FlowExecutionState.Completed
            && logger.Entries.Count(e => e.Message == "示例链路完成" && e.Level == FlowLogLevel.Warning) == 1,
            "示例 Action 未执行或日志参数未生效。");
    }
    private static async Task TestDocumentedAction()
    {
        var descriptor = Catalog.Find("example.repeat-log")!;
        Assert(descriptor.Parameters.Count == 6 && descriptor.Metadata.IconGeometry is not null, "文档元数据示例无效。");
        var graph = Graph(descriptor.Id);
        graph.Nodes[1].Parameters["Count"] = "2";
        graph.Nodes[1].Parameters["IntervalMs"] = "0";
        graph.Nodes[1].Parameters["Message"] = "文档示例";
        graph.Nodes[1].Parameters["Level"] = "Warning";
        var station = new FlowDefinitionBuilder(Catalog, Scripts).BuildStation(graph, "文档工位", type => (IFlowAction)Activator.CreateInstance(type)!);
        var logger = new RecordingLogger();
        var result = await new ProcessRunner<TestData>(new ProcessDefinition("文档").Add(station), logger).RunAsync(new TestData());
        Assert(result.State == FlowExecutionState.Completed
            && logger.Entries.Count(e => e.Message == "文档示例" && e.Level == FlowLogLevel.Warning) == 2, "文档 Action 参数未赋值或执行失败。");
    }
    private static async Task TestScript()
    {
        var graph = Graph("test.count");
        graph.Nodes[1].Mode = FlowExecutionMode.Script;
        graph.Nodes[1].Parameters["Count"] = "7";
        graph.Nodes[1].Script = "await Task.Delay(1, CancellationToken); Context.GetData<BarChip.Flow.Tests.TestData>().Total = (int)Parameters[\"Count\"]!; Context.Log(\"脚本\");";
        var station = new FlowDefinitionBuilder(Catalog, Scripts).BuildStation(graph, "工位", CreateBoundaryAction);
        graph.Nodes[1].Script = "throw new Exception();";
        var result = await Run(station);
        Assert(result.State == FlowExecutionState.Completed && result.Data.Total == 7 && result.Data.Trace.Count == 0, "脚本替代或快照失败。");
    }
    private static Task TestCompilation()
    {
        TestData.SideEffects = 0;
        Assert(!Scripts.Check("BarChip.Flow.Tests.TestData.SideEffects++;").Any(d => d.IsError), "有效脚本编译失败。");
        Assert(TestData.SideEffects == 0, "编译检查执行了代码。");
        var diagnostics = Scripts.Check("var a = 1;\nmissingSymbol();");
        Assert(diagnostics.Any(d => d.IsError && d.StartLine == 2 && d.StartColumn > 0), "未返回正确错误位置。");
        return Task.CompletedTask;
    }
    private static async Task TestScriptControl()
    {
        var graph = Graph("test.count"); var node = graph.Nodes[1]; node.Mode = FlowExecutionMode.Script;
        node.Script = "throw new InvalidOperationException(\"脚本失败\");";
        var builder = new FlowDefinitionBuilder(Catalog, Scripts);
        var result = await Run(builder.BuildStation(graph, "工位", CreateBoundaryAction));
        Assert(result.State == FlowExecutionState.Failed && result.Error is FlowActionExecutionException, "脚本异常未进入现有错误处理。");
        node.Script = "await Task.Delay(30000, CancellationToken);";
        var station = builder.BuildStation(graph, "工位", CreateBoundaryAction);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        result = await Run(station, cancellation.Token).WaitAsync(TimeSpan.FromSeconds(5));
        Assert(result.State == FlowExecutionState.Cancelled, "脚本未响应取消。");

        node.Script = "var data = Context.GetData<BarChip.Flow.Tests.TestData>(); "
            + "data.Entered.TrySetResult(true); await data.Continue.Task; "
            + "var pause = Context.WaitIfPausedAsync(CancellationToken); "
            + "data.Blocked.TrySetResult(!pause.IsCompleted); await pause; data.Total = 42;";
        var runner = new ProcessRunner<TestData>(new ProcessDefinition("暂停脚本")
            .Add(builder.BuildStation(graph, "工位", CreateBoundaryAction)));
        var data = new TestData();
        var execution = runner.RunAsync(data);
        try
        {
            await data.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            runner.Control.Pause();
            data.Continue.TrySetResult(true);
            Assert(await data.Blocked.Task.WaitAsync(TimeSpan.FromSeconds(5)) && !execution.IsCompleted,
                "脚本未等待现有引擎的暂停边界。");
            runner.Control.Resume();
            result = await execution.WaitAsync(TimeSpan.FromSeconds(5));
            Assert(result.State == FlowExecutionState.Completed && data.Total == 42, "脚本未在继续后完成。");
        }
        finally { runner.Control.Stop(); }
    }
    private static async Task TestIsolation()
    {
        var graph = Graph("test.count", "test.count");
        var instances = new List<CountingAction>();
        IFlowAction Create(Type type)
        {
            if (type != typeof(CountingAction)) return CreateBoundaryAction(type);
            var action = new CountingAction(new Marker()); instances.Add(action); return action;
        }
        var builder = new FlowDefinitionBuilder(Catalog, Scripts);
        var a = builder.BuildStation(graph, "A", Create);
        var b = builder.BuildStation(graph, "B", Create);
        var results = await Task.WhenAll(Run(a), Run(b));
        Assert(instances.Distinct().Count() == 4 && instances.All(action => action.Runs == 1), "节点或流程实例共享了 Action。");
        Assert(results.All(result => result.State == FlowExecutionState.Completed && result.Data.Total == 2), "并发流程数据串线。");
    }
}

public sealed class TestData
{
    public static int SideEffects;
    public int Total { get; set; }
    public List<string> Trace { get; } = new();
    public TaskCompletionSource<bool> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool> Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool> Blocked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
internal sealed class RecordingLogger : IFlowLogger
{
    public List<FlowLogEntry> Entries { get; } = new();
    public void Log(FlowLogEntry entry) => Entries.Add(entry);
}
public sealed class Marker { }

[FlowAction("test.count", "计数", SupportsScript = true)]
public sealed class CountingAction : FlowAction<TestData>
{
    private readonly Marker _marker;
    public static int Constructions;
    public int Runs { get; private set; }
    public CountingAction(Marker marker) { _marker = marker; Constructions++; }
    [FlowParameter("数量", DefaultValue = 1, Minimum = 0, Maximum = 100)] public int Count { get; set; }
    [FlowParameter("启用", DefaultValue = true)] public bool Enabled { get; set; }
    [FlowParameter("消息", DefaultValue = "hello")] public string Message { get; set; } = "";
    [FlowParameter("级别", DefaultValue = FlowLogLevel.Information)] public FlowLogLevel Level { get; set; }
    protected override Task ExecuteAsync(ProcessContext<TestData> context, CancellationToken cancellationToken)
    {
        if (_marker is null) throw new InvalidOperationException();
        Runs++; if (Enabled) context.Data.Total += Count;
        context.Data.Trace.Add(context.Action.Name);
        return Task.CompletedTask;
    }
}
public class UnlistedAction : IFlowAction
{
    public string Name => "不显示";
    public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken) => Task.CompletedTask;
}
