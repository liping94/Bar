# TcpCommunication

在 PSS BAR 中，运动控制连接通过 `IStationDevicesLease.GetMotionController(key)` 暴露为 `ITcpCommunicationClient`。运动指令及请求模型由业务 Action 按协议提供。仪表 TCP 和串口的字节流由[硬件通信基础库](../BarChip.Hardware.Core/README.md)管理。

`TcpCommunication` 是一个面向请求/响应模式的通用 TCP/IP 客户端，目标框架为 `netstandard2.0`。

服务端不需要知道客户端的 `TaskId`。`TaskId` 只由客户端用于暂存本地任务和在其他模块获取结果。

## 协议约定

每个请求和响应都是一帧数据：

```text
4 字节大端长度 + UTF-8 JSON
```

请求帧仅包含 `TRequest` 序列化后的 JSON，响应帧仅包含对应 `TResponse` 序列化后的 JSON，不包含 `TaskId`、`MessageId` 或其他包装对象。

同一连接采用严格 FIFO：客户端发送一条请求后，必须先收到该请求的响应，才会发送下一条请求。服务端只要按请求顺序返回响应即可。

## 初始化和连接

```csharp
using TcpCommunication;

var client = new TcpCommunicationClient(
    "192.168.1.10",
    9000,
    new TcpCommunicationOptions
    {
        DefaultTimeout = TimeSpan.FromSeconds(10),
        ReconnectAttempts = 3,
        ReconnectDelay = TimeSpan.FromSeconds(1)
    });

await client.ConnectAsync();
```

业务请求与响应类型由业务项目自行定义：

```csharp
public sealed class ReadStatusRequest
{
    public int DeviceId { get; set; }
}

public sealed class ReadStatusResponse
{
    public bool IsReady { get; set; }
}
```

## 发送并等待结果

```csharp
ReadStatusResponse response =
    await client.SendAndWaitAsync<ReadStatusRequest, ReadStatusResponse>(
        new ReadStatusRequest { DeviceId = 1 },
        timeout: TimeSpan.FromSeconds(5),
        cancellationToken: cancellationToken);
```

## 发送后稍后获取结果

```csharp
Guid taskId =
    await client.SendWithoutWaitingAsync<ReadStatusRequest, ReadStatusResponse>(
        new ReadStatusRequest { DeviceId = 1 },
        timeout: TimeSpan.FromSeconds(5),
        cancellationToken: cancellationToken);

// 可在其他 Action、服务或模块中调用。
ReadStatusResponse response =
    await client.WaitResponseAsync<ReadStatusResponse>(taskId);
```

`WaitResponseAsync` 传入的取消令牌只停止当前等待操作，不会取消已提交的客户端任务。

## 取消、超时与重连

- 请求在队列中被取消后不会发送给服务端。
- 请求已发送后被取消时，本地任务立即取消；客户端仍读取并丢弃该响应，以维持 FIFO 顺序。
- 超时后客户端关闭当前连接，当前请求以 `TimeoutException` 结束，再尝试重连。
- TCP 断开时，当前已发送请求以 `TcpConnectionClosedException` 结束，不会自动重发。
- 重连成功后，尚未发送的排队请求继续执行；重连次数耗尽后，剩余请求全部以连接异常结束。

## 可选 AOP 拦截器

普通使用不需要拦截器。需要统一日志、耗时统计或异常记录时，在构造客户端时传入 `ITcpInterceptor`：

```csharp
var logInterceptor = new DelegateTcpInterceptor(
    async (context, next) =>
    {
        Console.WriteLine($"开始发送任务: {context.TaskId}");
        await next(context);
        Console.WriteLine($"是否已发送: {context.IsSent}");
    });

var client = new TcpCommunicationClient(
    "192.168.1.10",
    9000,
    interceptors: new[] { logInterceptor });
```

使用结束后释放客户端：

```csharp
client.Dispose();
```


## 与工位硬件层的关系

运动控制访问通过硬件运行时及设备租约借用本客户端。当前单连接严格 FIFO，请求关联用本地 TaskId；它不表示服务端支持任意乱序响应。调用方仍需处理超时、取消和重连后的业务状态。整体分层见 [综合技术说明](../PROJECT_GUIDE.md)，设备借用方式见 [硬件层说明](../BarChip.Hardware/README.md)。
