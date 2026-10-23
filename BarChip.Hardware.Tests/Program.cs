using BarChip.Common.Models;
using BarChip.DeviceExamples;
using BarChip.Flow;
using BarChip.Hardware.Abstractions;
using FlowEngine;
using Instrument.Implements;
using Instrument.Interfaces;
using Spectrometer.Interfaces;
using Spectrometer.Models;

namespace BarChip.Hardware.Tests;

internal static partial class Program
{
    private static async Task<int> Main()
    {
        var tests = new (string, Func<Task>)[]
        {
            ("按 Key 租用多台同类设备、类型检查、物理锁与取消清理", KeyedDevices),
            ("型号注册、真实源表驱动与连接缓存", Reuse),
            ("未连接、未知型号、错误类型和工厂失败", Errors),
            ("同设备等待、取消及上下文防重入", Exclusivity),
            ("双设备部分申请取消与不同设备并发", MultipleDevices),
            ("等待期间重连不复用旧代连接", Generation),
            ("关闭时结束等待并延迟释放活动连接", Shutdown),
            ("文档三个 Action 经引擎完整执行", DocumentedActions),
            ("脚本设备注入、仅编译、异常与取消释放", Scripts),
            ("运控真实 TCP 复用、三设备锁及 lease 生命周期", MotionRuntime),
            ("运控 FIFO、取消、超时和自动重连不重发", MotionRecovery),
            ("运控文档 Action 与 C# 脚本完整执行", MotionActions)
        };
        var failed = 0;
        foreach (var (name, test) in tests)
        {
            try { await test().WaitAsync(TimeSpan.FromSeconds(30)); Console.WriteLine($"[PASS] {name}"); }
            catch (Exception ex) { failed++; Console.WriteLine($"[FAIL] {name}\n{ex}"); }
        }
        Console.WriteLine($"通过 {tests.Length - failed}/{tests.Length}");
        return failed == 0 ? 0 : 1;
    }

    private static void Assert(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }
    private static async Task Throws<T>(Func<Task> action, string? contains = null) where T : Exception
    {
        try { await action(); }
        catch (T ex) { Assert(contains is null || ex.Message.Contains(contains), ex.Message); return; }
        throw new Exception($"预期 {typeof(T).Name}");
    }
    private static HardwareDevice Source(Guid? id = null) => new(id ?? Guid.NewGuid(), StationDeviceKinds.SourceMeter, "源表", "Keithley 2602B");
    private static HardwareDevice Spectrum(Guid? id = null) => new(id ?? Guid.NewGuid(), StationDeviceKinds.Spectrometer, "光谱仪", "TestSpectrum");
    private static HardwareDriverRegistry Registry()
    {
        var registry = HardwareDriverRegistry.CreateBuiltIn();
        ExampleSpectrumDriver.RegisterForTests(registry);
        return registry;
    }
    private static FakeConnection Attach(HardwareRuntimeService service, HardwareDevice device)
    {
        var connection = new FakeConnection(); connection.Open(); service.Attach(device, connection); return connection;
    }

    private static async Task Reuse()
    {
        var registry = Registry();
        Assert(registry.Supports(StationDeviceKinds.SourceMeter, "  keithley2602b  "), "型号别名不兼容");
        await Throws<InvalidOperationException>(() => { registry.RegisterSourceMeter("2602B", (_, _) => throw new Exception()); return Task.CompletedTask; });
        using var service = new HardwareRuntimeService(registry);
        var source = Source(); var connection = Attach(service, source);
        var owner = new object();
        var lease = await service.AcquireAsync(owner, new[] { source });
        var driver = lease.SourceMeter;
        Assert(driver is Keithley2602B && driver.Channels.Count == 2, "未使用真实源表驱动");
        Assert(connection.Commands.Count == 0, "创建驱动发送了命令");
        await Throws<InvalidOperationException>(() => { _ = lease.Spectrometer; return Task.CompletedTask; });
        await Throws<InvalidOperationException>(() => service.DisconnectAsync(source.Id), "正在被流程使用");
        lease.Dispose(); lease.Dispose();
        await Throws<ObjectDisposedException>(() => { _ = lease.SourceMeter; return Task.CompletedTask; });
        using (var again = await service.AcquireAsync(owner, new[] { source }))
        {
            Assert(ReferenceEquals(driver, again.SourceMeter), "同一连接重复创建驱动");
            Assert(again.SourceMeter.Commands.Query("*IDN?") == "fake-device", "命令没有使用原连接");
        }
        Assert(connection.Disposals == 0, "释放使用权关闭了连接");
        await service.DisconnectAsync(source.Id);
        Assert(connection.Disposals == 1, "底层连接没有且仅释放一次");
        var next = Attach(service, source);
        using (var again = await service.AcquireAsync(owner, new[] { source }))
            Assert(!ReferenceEquals(driver, again.SourceMeter), "重连复用了旧实例");
        service.Dispose(); service.Dispose();
        Assert(next.Disposals == 1, "退出重复释放连接");
    }

    private static async Task Errors()
    {
        using var service = new HardwareRuntimeService(Registry());
        var source = Source();
        await Throws<InvalidOperationException>(() => service.AcquireAsync(new object(), new[] { source }), "尚未连接");
        var unknown = Spectrum() with { Model = "Unknown" }; var connection = Attach(service, unknown);
        await Throws<NotSupportedException>(() => service.AcquireAsync(new object(), new[] { unknown }), "尚未注册");
        Assert(connection.Commands.Count == 0 && !service.IsInUse(unknown.Id), "未知型号不应访问设备");
        var known = Source(); Attach(service, known);
        await Throws<InvalidOperationException>(() => service.AcquireAsync(new object(), new[] { known with { Kind = StationDeviceKinds.Spectrometer } }), "不一致");
        using var bad = new HardwareRuntimeService(new BadFactory());
        var failedConnection = Attach(bad, source);
        var owner = new object();
        await Throws<InvalidOperationException>(() => bad.AcquireAsync(owner, new[] { source }), "错误的驱动类型");
        await Throws<InvalidOperationException>(() => bad.AcquireAsync(owner, new[] { source }), "错误的驱动类型");
        Assert(!bad.IsInUse(source.Id) && failedConnection.Disposals == 0, "驱动失败泄漏锁或提前关闭连接");
        var registry = Registry();
        registry.RegisterSourceMeter("Fail", (_, _) => throw new IOException("构建失败"));
        using var failing = new HardwareRuntimeService(registry);
        var config = Source() with { Model = "Fail" }; Attach(failing, config);
        await Throws<IOException>(() => failing.AcquireAsync(owner, new[] { config }));
        Assert(!failing.IsInUse(config.Id), "工厂异常泄漏使用权");
    }

    private static async Task Exclusivity()
    {
        using var service = new HardwareRuntimeService(Registry());
        var source = Source(); Attach(service, source);
        var owner = new object(); var held = await service.AcquireAsync(owner, new[] { source });
        await Throws<InvalidOperationException>(() => service.AcquireAsync(owner, new[] { source }), "嵌套");
        using var cancellation = new CancellationTokenSource();
        var pending = service.AcquireAsync(new object(), new[] { source }, cancellation.Token);
        Assert(!pending.IsCompleted, "占用时未等待");
        cancellation.Cancel();
        await Throws<OperationCanceledException>(() => pending);
        var next = service.AcquireAsync(new object(), new[] { source });
        held.Dispose();
        using var lease = await next;
        Assert(service.IsInUse(source.Id), "没有交接使用权");
    }

    private static async Task MultipleDevices()
    {
        using var service = new HardwareRuntimeService(Registry());
        var source = Source(Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var spectrum = Spectrum(Guid.Parse("00000000-0000-0000-0000-000000000002"));
        Attach(service, source); Attach(service, spectrum);
        using (var held = await service.AcquireAsync(new object(), new[] { spectrum }))
        {
            using (var other = await service.AcquireAsync(new object(), new[] { source }))
                Assert(service.IsInUse(source.Id), "不同设备不能并行");
            using var cts = new CancellationTokenSource();
            var both = service.AcquireAsync(new object(), new[] { spectrum, source }, cts.Token);
            Assert(service.IsInUse(source.Id) && !both.IsCompleted, "没有按固定顺序申请");
            cts.Cancel(); await Throws<OperationCanceledException>(() => both);
            Assert(!service.IsInUse(source.Id) && service.IsInUse(spectrum.Id), "取消没有只释放本次部分使用权");
        }
        var first = await service.AcquireAsync(new object(), new[] { source, spectrum });
        var second = service.AcquireAsync(new object(), new[] { spectrum, source });
        first.Dispose();
        using var result = await second;
        Assert(result.SourceMeter is not null && result.Spectrometer is ExampleSpectrumDriver, "双设备申请失败");
    }

    private static async Task Generation()
    {
        using var service = new HardwareRuntimeService(Registry());
        var source = Source(Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var spectrum = Spectrum(Guid.Parse("00000000-0000-0000-0000-000000000002"));
        Attach(service, source); var old = Attach(service, spectrum);
        var held = await service.AcquireAsync(new object(), new[] { source });
        var pending = service.AcquireAsync(new object(), new[] { spectrum, source });
        await service.DisconnectAsync(spectrum.Id); Attach(service, spectrum);
        held.Dispose();
        await Throws<InvalidOperationException>(() => pending, "连接已改变");
        Assert(old.Disposals == 1 && !service.IsInUse(source.Id), "旧连接或部分申请泄漏");
    }

    private static async Task Shutdown()
    {
        var service = new HardwareRuntimeService(Registry());
        var source = Source(); var connection = Attach(service, source);
        var held = await service.AcquireAsync(new object(), new[] { source });
        var pending = service.AcquireAsync(new object(), new[] { source });
        service.Dispose();
        await Throws<OperationCanceledException>(() => pending);
        Assert(connection.Disposals == 0, "活动设备提前关闭");
        held.Dispose();
        Assert(connection.Disposals == 1, "退出后释放使用权没有关闭连接");
        await Throws<ObjectDisposedException>(() => service.AcquireAsync(new object(), new[] { source }));
    }

    private static async Task DocumentedActions()
    {
        using var service = new HardwareRuntimeService(Registry());
        var source = Source(); var spectrum = Spectrum();
        var sourceConnection = Attach(service, source); var spectrumConnection = Attach(service, spectrum);
        var hardware = new TestHardware(service, source, spectrum);
        var catalog = new ActionCatalog(typeof(SourceIdentityAction).Assembly);
        var scripts = new CSharpScriptService(hardware);
        var graph = FlowConfiguration.CreateEmpty();
        var previous = graph.Nodes[0];
        foreach (var id in new[] { "example.source.identity", "example.spectrum.read", "example.devices.read" })
        {
            var node = catalog.Find(id)!.CreateNode(0, 0); graph.Nodes.Add(node);
            if (id == "example.spectrum.read") node.Parameters["PointCount"] = "4";
            graph.Connections.Add(new() { SourceId = previous.Id, TargetId = node.Id }); previous = node;
        }
        graph.Connections.Add(new() { SourceId = previous.Id, TargetId = graph.Nodes[1].Id });
        var station = new FlowDefinitionBuilder(catalog, scripts).BuildStation(graph, "文档工位",
            type => (IFlowAction)(type.GetConstructor(new[] { typeof(IStationHardware) }) is not null
                ? Activator.CreateInstance(type, hardware)! : Activator.CreateInstance(type)!));
        Assert(sourceConnection.Commands.Count == 0 && spectrumConnection.Commands.Count == 0, "构建执行了设备操作");
        var result = await new ProcessRunner<SpectrumData>(new ProcessDefinition("文档").Add(station)).RunAsync(new SpectrumData());
        Assert(result.State == FlowExecutionState.Completed, result.Error?.ToString() ?? "执行失败");
        Assert(result.Data.Power.Length == 4 && sourceConnection.Commands.Count == 2 && spectrumConnection.Commands.Count == 2, "文档示例没有访问两个设备");
        Assert(!service.IsInUse(source.Id) && !service.IsInUse(spectrum.Id), "Action 完成未释放使用权");
    }

    private static async Task Scripts()
    {
        using var service = new HardwareRuntimeService(Registry());
        var source = Source(); var spectrum = Spectrum();
        var connection = Attach(service, source); Attach(service, spectrum);
        var hardware = new TestHardware(service, source, spectrum);
        var scripts = new CSharpScriptService(hardware);
        var script = "using (var devices = await Hardware.AcquireAsync(Context, StationDeviceKinds.SourceMeter | StationDeviceKinds.Spectrometer, CancellationToken)) { " +
                     "Context.Log(devices.SourceMeter.Commands.Query((string)Parameters[\"Command\"])); var spectrum = devices.Spectrometer; }";
        var diagnostics = scripts.Check(script);
        Assert(!diagnostics.Any(d => d.IsError), "设备脚本不能编译：" + string.Join("; ", diagnostics.Select(d => d.Message)));
        Assert(connection.Commands.Count == 0 && hardware.Calls == 0, "检查脚本访问了设备");
        async Task<ProcessExecutionResult<object>> Run(string text, CancellationToken token = default)
        {
            var station = new StationDefinition("脚本工位").Add(new ScriptAction(scripts, text));
            return await new ProcessRunner<object>(new ProcessDefinition("脚本").Add(station)).RunAsync(new object(), token);
        }
        Assert((await Run(script)).State == FlowExecutionState.Completed, "设备脚本执行失败");
        Assert((await Run(script[..^1] + " throw new Exception(\"测试异常\"); }")).State == FlowExecutionState.Failed, "脚本异常未传递");
        Assert(!service.IsInUse(source.Id) && !service.IsInUse(spectrum.Id), "异常脚本泄漏使用权");
        using var cts = new CancellationTokenSource();
        hardware.Acquired = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = Run(script[..^1] + " await Task.Delay(Timeout.Infinite, CancellationToken); }", cts.Token);
        await hardware.Acquired.Task;
        cts.Cancel();
        Assert((await pending).State == FlowExecutionState.Cancelled, "脚本协作取消失败");
        Assert(!service.IsInUse(source.Id) && !service.IsInUse(spectrum.Id), "取消脚本泄漏使用权");
    }

    private sealed class ScriptAction(CSharpScriptService scripts, string text) : IFlowAction
    {
        public string Name => "脚本";
        public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
            => scripts.ExecuteAsync(text, context, new Dictionary<string, object?> { ["Command"] = "*IDN?" }, cancellationToken);
    }
    private sealed class TestHardware(HardwareRuntimeService runtime, HardwareDevice source, HardwareDevice spectrum) : IStationHardware
    {
        public int Calls;
        public TaskCompletionSource<bool>? Acquired;
        public Task<IStationDevicesLease> AcquireAsync(IProcessContext context, IReadOnlyCollection<StationDeviceRequest> requests, CancellationToken cancellationToken = default)
            => runtime.AcquireAsync(context, requests.ToDictionary(r => r.Key, r => r.Kind == StationDeviceKinds.SourceMeter ? source : spectrum), cancellationToken);
        public async Task<IStationDevicesLease> AcquireAsync(IProcessContext context, StationDeviceKinds requiredDevices, CancellationToken cancellationToken = default)
        {
            Calls++;
            var devices = new[] { source, spectrum }.Where(d => requiredDevices.HasFlag(d.Kind)).ToArray();
            var lease = await runtime.AcquireAsync(context, devices, cancellationToken);
            Acquired?.TrySetResult(true);
            return lease;
        }
    }
    private sealed class BadFactory : IHardwareDriverFactory
    {
        public bool Supports(StationDeviceKinds kind, string model) => true;
        public ValueTask<object> CreateAsync(HardwareDriverContext context, CancellationToken cancellationToken) => new(new object());
    }
    private sealed class FakeConnection : ICommunication
    {
        public bool IsConnected { get; private set; }
        public int Disposals;
        public List<string> Commands { get; } = new();
        public void Open() => IsConnected = true;
        public void Close() => IsConnected = false;
        public void Dispose() { Disposals++; Close(); }
        public void Write(string command) => Commands.Add(command);
        public string Read() => "fake-data";
        public string Query(string command) { Write(command); return "fake-device"; }
    }
}
