using BarChip.DeviceExamples;
using BarChip.Flow;
using BarChip.Hardware.Abstractions;
using BarChip.TestSupport;
using FlowEngine;
using Newtonsoft.Json.Linq;
using TcpCommunication;

namespace BarChip.Hardware.Tests;

internal static partial class Program
{
    private static HardwareDevice Motion(Guid? id = null) => new(id ?? Guid.NewGuid(), StationDeviceKinds.MotionController, "运控", "任意型号");
    private static TcpCommunicationClient MotionClient(int port) => new("127.0.0.1", port,
        new() { DefaultTimeout = TimeSpan.FromSeconds(2), ReconnectDelay = TimeSpan.FromMilliseconds(15) });
    private static async Task Until(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }

    private static async Task MotionRuntime()
    {
        Assert((int)StationDeviceKinds.MotionController == 4 && StationDeviceKinds.Monitor == StationDeviceKinds.MotionController
            && (StationDeviceKinds.SourceMeter | StationDeviceKinds.Spectrometer) != StationDeviceKinds.MotionController, "设备位标志冲突");
        await using var server = new LoopbackMotionServer();
        using var client = MotionClient(server.Port);
        await client.ConnectAsync();
        using var runtime = new HardwareRuntimeService(Registry());
        var motion = Motion(); var source = Source(); var spectrum = Spectrum();
        Attach(runtime, source); Attach(runtime, spectrum); runtime.AttachMotion(motion, client);
        await Until(() => server.Connections == 1);
        Assert(server.Requests.IsEmpty && runtime.SupportsDriver(motion), "连接不应发送命令或要求型号注册");
        var owner = new object();
        var lease = await runtime.AcquireAsync(owner, new[] { motion, source, spectrum });
        Assert(lease.SourceMeter is not null && lease.Spectrometer is not null, "联合申请遗漏仪器");
        Assert(ReferenceEquals(lease.Monitor, lease.MotionController), "兼容属性返回不同客户端");
        var borrowed = lease.MotionController;
        var response = await borrowed.SendAndWaitAsync<object, JObject>(new { Sequence = 7 });
        Assert((int)response["Sequence"]! == 7, "长度头/JSON 数据不正确");
        await Throws<InvalidOperationException>(() => runtime.AcquireAsync(owner, new[] { motion }));
        await Throws<InvalidOperationException>(() => runtime.DisconnectAsync(motion.Id));
        using var cancel = new CancellationTokenSource();
        var waiting = runtime.AcquireAsync(new object(), new[] { motion }, cancel.Token);
        Assert(!waiting.IsCompleted, "共用设备没有排队");
        cancel.Cancel(); await Throws<OperationCanceledException>(async () => await waiting);
        lease.Dispose();
        Assert(client.IsConnected && !runtime.IsInUse(motion.Id), "释放使用权关闭了连接或未解锁");
        await Throws<ObjectDisposedException>(() => borrowed.SendAndWaitAsync<object, JObject>(new { Sequence = 8 }));
        using (var next = await runtime.AcquireAsync(new object(), new[] { motion }))
        {
            var id = await next.MotionController.SendWithoutWaitingAsync<object, JObject>(new { Sequence = 9 });
            Assert((int)(await next.MotionController.WaitResponseAsync<JObject>(id))["Sequence"]! == 9, "按任务编号读取失败");
            next.MotionController.Dispose();
            Assert(client.IsConnected, "借用客户端 Dispose 关闭了全局会话");
        }
        Assert(server.Connections == 1, "重复申请创建了第二条 TCP 连接");
        // 三设备申请拿到第一把锁后取消，已拿到的锁也必须释放。
        using (var blocker = await runtime.AcquireAsync(new object(), new[] { motion }))
        {
            using var cts = new CancellationTokenSource();
            var pending = runtime.AcquireAsync(new object(), new[] { source, spectrum, motion }, cts.Token);
            cts.Cancel(); await Throws<OperationCanceledException>(async () => await pending);
        }
        using (await runtime.AcquireAsync(new object(), new[] { source, spectrum, motion })) { }
        var active = await runtime.AcquireAsync(new object(), new[] { motion });
        var pendingAtShutdown = runtime.AcquireAsync(new object(), new[] { motion });
        runtime.Dispose();
        await Throws<OperationCanceledException>(async () => await pendingAtShutdown);
        Assert(client.IsConnected, "退出时提前关闭活动 lease");
        active.Dispose();
        Assert(client.State == TcpConnectionState.Disposed, "最后一个 lease 结束未关闭会话");
    }

    private static async Task MotionRecovery()
    {
        await using var server = new LoopbackMotionServer();
        using var client = MotionClient(server.Port);
        var states = new System.Collections.Concurrent.ConcurrentQueue<TcpConnectionState>();
        client.ConnectionStateChanged += (_, e) => states.Enqueue(e.State);
        await client.ConnectAsync();
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Reply = async (json, token) => { await gate.Task.WaitAsync(token); return json; };
        using var cancel = new CancellationTokenSource();
        var first = client.SendAndWaitAsync<object, JObject>(new { Sequence = 1 }, cancellationToken: cancel.Token);
        await Until(() => server.Requests.Count == 1);
        cancel.Cancel(); await Throws<OperationCanceledException>(async () => await first);
        var second = client.SendAndWaitAsync<object, JObject>(new { Sequence = 2 });
        await Task.Delay(40);
        Assert(server.Requests.Count == 1, "前一条响应未处理就发送了下一条");
        gate.SetResult(true);
        Assert((int)(await second)["Sequence"]! == 2, "取消后的 FIFO 响应错配");
        server.Reply = async (json, token) =>
        {
            if ((int)JObject.Parse(json)["Sequence"]! == 3) await Task.Delay(300, token);
            return json;
        };
        await Throws<TimeoutException>(() => client.SendAndWaitAsync<object, JObject>(new { Sequence = 3 }, TimeSpan.FromMilliseconds(80)));
        await Until(() => server.Connections == 2 && client.IsConnected);
        Assert((int)(await client.SendAndWaitAsync<object, JObject>(new { Sequence = 4 }))["Sequence"]! == 4, "重连后的通信失败");
        Assert(server.Requests.Count(json => (int)JObject.Parse(json)["Sequence"]! == 3) == 1, "重连重发了已发送请求");
        Assert(states.Contains(TcpConnectionState.Reconnecting), "未发布重连状态");
        server.StopAccepting(); server.Reply = (_, _) => Task.FromResult<string?>(null);
        await Throws<TcpConnectionClosedException>(() => client.SendAndWaitAsync<object, JObject>(new { Sequence = 5 }));
        await Until(() => client.State == TcpConnectionState.Failed);
        Assert(!client.IsConnected, "重连耗尽仍标记已连接");
    }

    private static async Task MotionActions()
    {
        await using var server = new LoopbackMotionServer();
        using var client = MotionClient(server.Port); await client.ConnectAsync();
        using var runtime = new HardwareRuntimeService(Registry());
        var motion = Motion(); runtime.AttachMotion(motion, client);
        var hardware = new MotionTestHardware(runtime, motion);
        var action = new MotionEchoAction(hardware);
        var definition = new ProcessDefinition("运控示例").Add(new StationDefinition("运控工位").Add(action));
        var result = await new ProcessRunner<object>(definition).RunAsync(new object());
        Assert(result.State == FlowExecutionState.Completed, result.Error?.ToString() ?? "Action 失败");
        var scripts = new CSharpScriptService(hardware);
        const string script = "using (var devices = await Hardware.AcquireAsync(Context, StationDeviceKinds.Monitor, CancellationToken)) { "
            + "ITcpCommunicationClient client = devices.MotionController; "
            + "await client.SendAndWaitAsync<int, int>(42, cancellationToken: CancellationToken); }";
        Assert(!scripts.Check(script).Any(d => d.IsError), "运控脚本无法编译");
        definition = new ProcessDefinition("运控脚本").Add(new StationDefinition("脚本工位").Add(new ScriptAction(scripts, script)));
        result = await new ProcessRunner<object>(definition).RunAsync(new object());
        Assert(result.State == FlowExecutionState.Completed && !runtime.IsInUse(motion.Id), result.Error?.ToString() ?? "脚本使用权未释放");
        Assert(server.Requests.Count == 2 && server.Connections == 1, "Action 与脚本未复用 TCP 会话");
    }
    private sealed class MotionTestHardware(HardwareRuntimeService runtime, HardwareDevice motion) : IStationHardware
    {
        public Task<IStationDevicesLease> AcquireAsync(IProcessContext context, IReadOnlyCollection<StationDeviceRequest> requests, CancellationToken cancellationToken = default)
            => runtime.AcquireAsync(context, requests.ToDictionary(r => r.Key, _ => motion), cancellationToken);
        public Task<IStationDevicesLease> AcquireAsync(IProcessContext context, StationDeviceKinds requiredDevices, CancellationToken cancellationToken = default)
            => runtime.AcquireAsync(context, new[] { motion }, cancellationToken);
    }
}
