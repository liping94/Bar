# FlowEngine

`FlowEngine` 是一个工控流程执行引擎，目标框架为 `netstandard2.0`。

本页示例自定义业务数据来演示引擎。PSS BAR 的业务层使用 `OperationExecutionService` 把保存的流程图变成可执行工位定义，并建立每颗 Chip 的执行范围。开发应用内 Action 时使用 [Flow 的完整 Action 示例](../PROJECT_GUIDE.md#11-新增-action-并接入曲线)。

一个流程由多个工位组成；工位按添加顺序串行执行；工位中的 Action 也按添加顺序串行执行。每个 Action 都是业务方自行实现的异步任务。

```text
上料工位
  -> 上料 Action
电气测试工位
  -> LIV 测试 Action
  -> SOA 测试 Action
下料工位
  -> 下料 Action
```

每次执行一件物料时，调用方创建独立的业务数据对象。该对象会在整条流程中传递，所有 Action 都可以读取已有数据并写入新的中间结果或测试结果。

## 1. 定义业务数据与配置

引擎不定义任何业务字段，以下类型完全由业务项目自行扩展。

```csharp
public sealed class MyProcessData
{
    public string MaterialId { get; set; } = string.Empty;

    public string? LivResult { get; set; }

    public bool SoaPassed { get; set; }
}

// 所有工位共用的固定配置。
public sealed class MyCommonSettings
{
    public string DeviceCode { get; set; } = string.Empty;
}

// 当前工位专用的固定配置。
public sealed class MyStationSettings
{
    public int Channel { get; set; }
}
```

数据和配置的归属建议如下：

- 物料编号、当前产品信息、测试结果和中间状态放入 `TData`。
- 所有工位固定共用的参数放入流程级公共配置。
- 通道、端口、工位地址、当前工位超时等固定参数放入工位级配置。
- 每件物料可能不同的参数放入 `TData`，不要放入流程定义。

## 2. 实现直接交给 Runner 的 Action

通过 `StationDefinition.Add(action)` 直接交给 `ProcessRunner<TData>` 执行时，可以继承 `FlowAction<TData>`。该基类接收 Runner 创建的 `ProcessContext<TData>`。BarChip 的流程图会包装上下文，图节点请直接实现 `IFlowAction` 并调用 `context.GetData<TData>()`。图节点的注册和自定义试运行数据示例见 [BarChip.Flow](../BarChip.Flow/README.md#注册与编写)。

Action 构造函数只注入它自身依赖的设备服务。运行时需要的数据、公共配置和工位配置都从上下文读取。

```csharp
public interface ILivTester
{
    Task<string> TestAsync(
        string materialId,
        int channel,
        CancellationToken cancellationToken);
}

public sealed class LivTestAction : FlowAction<MyProcessData>
{
    private readonly ILivTester _tester;

    public LivTestAction(ILivTester tester)
    {
        _tester = tester;
    }

    public override string Name => "LIV 测试";

    protected override async Task ExecuteAsync(
        ProcessContext<MyProcessData> context,
        CancellationToken cancellationToken)
    {
        var data = context.Data;
        var common = context.GetCommonSettings<MyCommonSettings>();
        var station = context.GetStationSettings<MyStationSettings>();

        context.Log($"设备 {common.DeviceCode} 开始 LIV 测试。");

        data.LivResult = await _tester.TestAsync(
            data.MaterialId,
            station.Channel,
            cancellationToken);
    }
}
```

后续 Action 直接读取同一个 `context.Data`，并自行检查所需前置数据：

```csharp
public sealed class SoaTestAction : FlowAction<MyProcessData>
{
    protected override Task ExecuteAsync(
        ProcessContext<MyProcessData> context,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(context.Data.LivResult))
        {
            throw new InvalidOperationException("执行 SOA 测试前必须先完成 LIV 测试。");
        }

        context.Data.SoaPassed = true;
        return Task.CompletedTask;
    }
}
```

同一个底层设备服务可以被多个不同业务 Action 复用。不同工位有不同前置检查、设备地址或异常恢复策略时，应实现不同的 Action，而不是在同一个 Action 中根据工位名称写分支。

## 3. 使用 Add().Add() 定义流程

```csharp
var process = new ProcessDefinition("物料测试流程")
    .WithCommonSettings(new MyCommonSettings
    {
        DeviceCode = "TEST-01"
    })
    .Add(
        new StationDefinition("上料工位")
            .WithSettings(new MyStationSettings { Channel = 1 })
            .Add(new LoadingAction(loader)))
    .Add(
        new StationDefinition("电气测试工位")
            .WithSettings(new MyStationSettings { Channel = 2 })
            .Add(new LivTestAction(livTester))
            .Add(new SoaTestAction()))
    .Add(
        new StationDefinition("下料工位")
            .WithSettings(new MyStationSettings { Channel = 3 })
            .Add(new UnloadingAction(unloader)));
```

流程级公共配置和工位配置内部虽然以 `object` 保存，但业务代码不直接访问 `object`。Action 必须通过泛型方法读取：

```csharp
var common = context.GetCommonSettings<MyCommonSettings>();
var station = context.GetStationSettings<MyStationSettings>();
```

缺少配置或配置类型错误时，流程会进入 `Failed` 状态并在结果中返回错误信息。

## 4. 执行流程

`ProcessRunner<TData>` 对应一次流程实例，只能执行一次。每件物料都应创建新的 Runner 和新的业务数据对象。

```csharp
var data = new MyProcessData
{
    MaterialId = "M-001"
};

var runner = new ProcessRunner<MyProcessData>(process);
var result = await runner.RunAsync(data);

Console.WriteLine(result.State);

if (result.State == FlowExecutionState.Failed)
{
    Console.WriteLine(result.Error);
}
```

执行结果状态包括：

- `Completed`：全部工位和 Action 执行完成。
- `EndedEarly`：业务调用 `context.EndFlow(reason)` 后结束普通步骤并运行收尾处理。
- `Cancelled`：调用 `Stop()` 或外部取消令牌触发终止。
- `Failed`：任一 Action 抛出异常，后续 Action 和工位不再执行。

## 5. 暂停、继续与终止

```csharp
var runner = new ProcessRunner<MyProcessData>(process);
var executionTask = runner.RunAsync(new MyProcessData
{
    MaterialId = "M-001"
});

runner.Control.Pause();
runner.Control.Resume();
runner.Control.Stop();

var result = await executionTask;
```

暂停为协作式暂停。长时间运行的 Action 应在安全步骤之间调用：

```csharp
await context.WaitIfPausedAsync(cancellationToken);
```

停止会取消 Action 收到的 `CancellationToken`。Action 应继续将此令牌传递给设备调用、网络请求和 `Task.Delay` 等异步操作。

## 6. 日志与 IFlowAction

Action 可通过 `context.Log(...)` 写入流程日志。创建 `ProcessRunner<TData>` 时可传入 `IFlowLogger` 实现接收日志。

直接实现 `IFlowAction` 可用于顺序执行和图节点。通过 `IProcessContext` 获取业务数据和配置。

```csharp
public sealed class CustomAction : IFlowAction
{
    public string Name => "自定义动作";

    public Task ExecuteAsync(
        IProcessContext context,
        CancellationToken cancellationToken)
    {
        var data = context.GetData<MyProcessData>();
        data.SoaPassed = true;
        return Task.CompletedTask;
    }
}
```

## 7. 构建

```powershell
dotnet build FlowEngine/FlowEngine.csproj
```

项目使用 `netstandard2.0`；在 `.NET Framework 4.6.2` 项目中引用时，需要安装对应的 Developer Pack。


## 在 BarChip 中的位置

引擎保持与 WPF、仪器协议无关。流程图的动作发现、分支校验、按出口选边和脚本转换由 [BarChip.Flow](../BarChip.Flow/README.md) 完成，以图动作交给本项目执行。每次运行使用独立数据和配置快照；暂停与停止需要动作协作响应。完整链路见 [综合技术说明](../PROJECT_GUIDE.md)。

## 正常提前结束和独立收尾

动作调用 `context.EndFlow("原因");` 后应立即返回。请求保存在当前 Runner 的控制器中；后续普通动作和后续工位不再运行。自定义内层循环可检查 `context.IsEndRequested`。第一次请求保留原因，不取消令牌；取消和真实异常仍优先返回 Cancelled / Failed。

通过 `station.WithCompletion(action)` 注册独立结束处理：正常完成或主动提前结束执行一次，失败、停止不执行。结束处理自身失败时返回 Failed。资源释放仍放在动作的 `using` / `finally` 中。

提前结束结果为 `FlowExecutionState.EndedEarly`，`ProcessExecutionResult.EndReason` 保存原因。宿主应单独显示和处理它，不能当作完整测试成功。工位信号会话与 Bar/Chip 调度由业务层负责，引擎不包含这些概念。

`IProcessContext` 的 `SelectOutput`、`SelectedOutput`、`LastError` 为图执行适配器提供统一契约；普通 `.Add(action)` 顺序执行不自行解释出口。分支、异常恢复及逐颗调度见 [工位协作与分支流程](../BarChip.Flow/工位协作与分支流程.md)。
