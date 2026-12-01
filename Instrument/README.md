# Instrument

通用 TCP/COM 通信与 `InstrumentBase` 位于 [BarChip.Hardware.Core](../BarChip.Hardware.Core/README.md) 的 `BarChip.Hardware.Core.Implements` 命名空间，`ICommunication` 与通用连接配置位于 `BarChip.Hardware.Core.Interfaces`。生产 Action 通过[工位设备租约](../PROJECT_GUIDE.md#122-从工位取得真实仪表)取得 `ISourceMeter`，再调用本页说明的通道接口。

仪器类库提供原始命令、源表通道、TSP 脚本和数字万用表测量。直接创建的仪器拥有连接；应用中的硬件运行时拥有连接，驱动只借用。驱动构造函数只保存配置和建立通道，不打开端口、不发送指令。

## 连接配置

| 配置类型 | 主要参数 | 通信实现 |
| --- | --- | --- |
| `LanOption` | `IpAddress`、`Port` | TCP |
| `SerialOption` | `PortName`、`BaudRate`、`DataBits`、`Parity`、`StopBits`、`Handshake` | Windows COM |
| `VisaOption` | `ResourceName` | VISA |

`Timeout` 默认 3000 ms，作为每次完整交换的默认预算；`ConnectTimeout` 单独控制连接超时，未设置时沿用 `Timeout`。配置类型决定接口，VISA 按完整资源名识别接口。

### PSS 13041：TCP

```csharp
using BarChip.Hardware.Core.Interfaces;
using Instrument.Implements;

using var source = new Pss13041(new LanOption
{
    IpAddress = "192.168.1.100",
    Port = 5025, // 改为设备实际端口
    Timeout = 3000,
    ConnectTimeout = 5000
});
source.Open();

// 两个字符串均由调用者按设备手册提供，包含协议要求的 ch 索引。
void SendAndQuery(string command, string queryCommand)
{
    source.Execute(command);
    string response = source.Query(queryCommand, new CommandOptions
    {
        Timeout = TimeSpan.FromSeconds(5)
    });
    Console.WriteLine(response);
}
```

`Execute` 只发送，`Query` 在同一事务内发送并读取一行，`Read` 读取下一行。具有延迟或多行响应的设备操作应在驱动中封装为一个事务，不能在流程中将多个裸调用当作一个原子操作。

### PSS 13041：COM 串口

```csharp
using System.IO.Ports;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Implements;

using var source = new Pss13041(new SerialOption
{
    PortName = "COM1",
    BaudRate = 9600,
    DataBits = 8,
    Parity = Parity.None,
    StopBits = StopBits.One,
    Handshake = Handshake.None,
    Timeout = 3000
});
source.Open();
```

串口默认 9600 / 8N1、无流控。RTS/CTS 使用 `Handshake.RequestToSend`，各参数必须与设备一致。13042、13043 使用相同配置类型，三个型号都通过 `PssSourceMeterBase` 复用系列结构。

PSS 目前提供连接及原始指令入口。物理路数由各型号的 `PhysicalChannelCount` 声明。通用测量协议尚未接入，三个型号的 `Channels` 为空，运行时 `ChannelCount` 为 0。

### VISA

```csharp
using Instrument.Implements;
using Instrument.Interfaces;

using var source = new Keithley2602B(new VisaOption
{
    ResourceName = "GPIB0::1::INSTR",
    Timeout = 3000
});
source.Open();
var identity = source.Query("*IDN?");
```

ASRL INSTR 对应 Serial，TCPIP SOCKET 对应 TCP，GPIB INSTR 对应 GPIB，TCPIP INSTR 对应 VXI-11。需要设置 COM 波特率时直接使用 `SerialOption`。VISA 需要机器上安装对应运行环境。

## 原始命令与通信边界

| 层 | 职责 |
| --- | --- |
| `ICommunication` / TCP、Serial、VISA 实现 | 连接和字节读写，发布真实连接状态；不提供文本 Query |
| `InstrumentBase` | 编码、结束符、响应边界、事务互斥、总超时和取消 |
| 具体仪器及通道 | 设备协议、SI 参数转换和结果解析 |
| 流程层 | 暗电流、LIV、发散角等业务组合 |

`SourceMeter` 在仪器收发之上集中管理通道集合、活动通道和共享触发资源。多个固定直流通道可以同时输出，脉冲或扫描独占整机；通用 `InstrumentBase` 只提供事务访问检查扩展点，不保存通道状态。

`IInstrument` 直接提供 `Open / Close / Execute / Query / Read`，不再有单独的命令执行器或 `Commands` 属性。`InstrumentBase` 默认使用严格 ASCII、LF，接收 LF 或 CRLF，只移除协议结束符，保留正文首尾空白。其他编码或结束符由具体驱动覆盖，通信层不追加换行。

派生驱动使用 `QueryLines / ReadLines` 读取指定行数，使用 `QueryBytes / ReadBytes` 读取指定字节数；`Transaction` 将配置和多个读写组合在同一把物理会话锁内。嵌套操作继承外层剩余预算，锁等待也计入超时。万用表的“配置量程 + 测量查询”已按此方式执行。

```csharp
// 驱动内部的组合操作示意
return Transaction(() =>
{
    Execute(configurationCommand);
    return QueryLines(measurementCommand, 2);
}, options);
```

`CommandOptions` 包含 `TimeSpan? Timeout`、`CancellationToken` 和 `MaxResponseBytes`（默认 16 MiB）。长度上限对整次交换累计生效。同步 I/O 只能在当前读写返回后检查取消，最迟受当前剩余超时限制。VISA 文本读取启用相应结束字符，二进制读取关闭结束字符处理，并保留原生 EOI/EOM；提前结束的定长帧会失败。初始化不统一发送 Clear，由实际型号决定。

已写出查询后的超时、取消、断线、响应超长或不完整帧会使会话进入 `Faulted`，关闭底层连接并通知宿主。下一次查询不能读取迟到的旧响应。尚未开始 I/O 的取消或排队超时不会破坏连接。有未消费的缓冲响应时禁止发送新命令，多行协议必须使用完整多行事务。

正常 `Close` 后可以 `Open`；`Dispose` 后禁止使用；`Faulted` 后必须由连接所有者创建新会话和新驱动，不自动重发输出命令。停止输出失败时 `IsOutputOffConfirmed` 保持 `false`，并使会话失效；关闭连接本身不能作为已停止物理输出的确认。

## 统一源表通道

`ISourceMeter` 负责 `Definition`、`ChannelCount`、`Channels` 和 `Channel(name)`；`ISmuChannel` 只有统一的 `Configure / Start / ReadResult / Stop` 操作，以及规格和状态。电流/电压、直流/脉冲、固定/扫描都由 `SmuConfiguration` 表达。

```csharp
using BarChip.Hardware.Core.Interfaces;
using Instrument.Implements;
using Instrument.Interfaces;
using Instrument.Models;

using var smu = new Keithley2602B(new LanOption
{
    IpAddress = "192.168.1.10",
    Port = 2025
});
smu.Open();
var channel = smu.Channel("a"); // 等价于 smu.ChannelA，协议地址 smua
channel.Configure(new SmuConfiguration
{
    SourceMode = SourceMode.Current,
    OutputMode = SmuOutputMode.Dc,
    Level = 0.001,                 // 1 mA，传入值单位为 A
    VoltageLimitVolts = 5,
    ResultTimeout = TimeSpan.FromSeconds(10)
});
try
{
    channel.Start();
    var result = channel.ReadResult();
    Console.WriteLine(result.Points[0].VoltageVolts);
}
finally
{
    channel.Stop();
}
```

以上展示基础生命周期；流程层优先调用 `BarChip.Flow.Measurements.SourceMeterMeasurements.Measure`，它在测量失败时保留原异常，并将停止失败附在异常数据中。

- 固定输出（直流或脉冲）持续到 `Stop`；`ReadResult` 读取一个 I/V 点，不自行停止。
- 有限扫描设置 `Sweep = new SmuSweepConfiguration(start, stop, pointCount)`，完成后设备侧关闭输出，`ReadResult` 返回全部点并确认输出已关闭，完成结果可重复读取。仍应调用 `Stop` 释放本次运行资源。
- 脉冲设置 `OutputMode = SmuOutputMode.Pulse`，并提供 `PulseWidth / PulsePeriod / MeasurementDelay`；扫描点周期使用脉冲周期或直流的 `PointInterval`。时间统一为 `TimeSpan`。
- 输出、保护、量程和结果使用 A / V，数值保留正负号。`SmuReading.RawResponse` 保留单点文本，`SmuResult.RawResponses` 保存完整测量响应行及原始空白。
- `Configure` 校验通用数值关系，并复制可变的触发线集合；具体通道通过 `ValidateConfiguration` 直接检查设备支持的模式和参数限制。`ResultTimeout` 覆盖本次结果读取的默认预算，包含等待扫描完成及完整读取。
- 从 `Start` 到结果消费和 `Stop`，父仪器登记运行归属。原始命令入口拒绝无关调用；固定直流通道可并存，脉冲和扫描占用整机共享触发资源。
- 通道状态为 `Unconfigured / Ready / Running / Completed / Faulted`；初始状态不宣称输出已关闭。`IsOutputOffConfirmed` 只有在设备实际确认后才为 `true`。

Keithley 2602B 直接继承 `SourceMeter`，a / b 分别映射 smua / smub；TSP 脚本构建、指令和解析集中在 `TspSmuChannel`，直接借用父仪器收发。当前通过模拟收发验证了脚本生成和解析，触发时序、脉冲精度和设备实际执行仍须实机验收。

## 数字万用表

```csharp
using BarChip.Hardware.Core.Interfaces;
using Instrument.Implements;

using var dmm = new KeithleyDmm6500(new LanOption
{
    IpAddress = "192.168.1.20",
    Port = 5025
});
dmm.Open();
var voltage = dmm.MeasureDcVoltage(range: null, nplc: 1);
var current = dmm.MeasureDcCurrent(range: 0.01);
var resistance = dmm.MeasureResistance();
var fourWire = dmm.MeasureFourWireResistance(range: 1000, nplc: 1);
var error = dmm.GetNextError();
```

`range: null` 使用自动量程，`nplc: null` 保留仪器设置；显式范围和 NPLC 必须是有限正数。DMM6500 结果来源标识为 `dmm6500`。

DMM7512 由两个独立连接的模块组成：

```csharp
using BarChip.Hardware.Core.Interfaces;
using Instrument.Implements;

using var dmm = new KeithleyDmm7512(
    new LanOption { IpAddress = "192.168.1.31", Port = 5025 },
    new LanOption { IpAddress = "192.168.1.32", Port = 5025 });
dmm.Open();
var voltage = dmm.Module1.MeasureDcVoltage();
var current = dmm.Module2.MeasureDcCurrent();
```

结果来源分别为 `module1`、`module2`。第二模块构造失败释放第一模块，第二模块打开失败关闭第一模块。

## 创建通道和自动注册

`HardwareModelAttribute` 声明稳定 ID、显示名、`SupportedConnectionModes` 和可选的 `PhysicalChannelCount`。型号确认物理路数后可以声明该数值，供硬件页离线显示。驱动构造函数为支持通用测量的实际通道创建对象。以下是 Keithley 的实际结构：

```csharp
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

[HardwareModel("keithley.2602b", "Keithley 2602B", PhysicalChannelCount = 2,
    SupportedConnectionModes = new[]
    {
        InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial,
        InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11
    })]
public sealed class Keithley2602B : SourceMeter
{
    public Keithley2602B(InstrumentOption options) : base(options)
    {
        RegisterChannel(new TspSmuChannel(this, "a", "smua"));
        RegisterChannel(new TspSmuChannel(this, "b", "smub"));
    }
}
```

`ChannelCount` 直接返回已创建通道的数量。型号只需展示物理路数时，声明 `PhysicalChannelCount` 即可。协议和编号规则一致的多路型号可以循环创建通用测量通道。名称与协议地址重复、通道借用错误父仪器的连接会在注册时拒绝。

通道继承 `SmuChannel`，构造时调用 `base(instrument, name, protocolAddress)`，实现 `StartCore / ReadCore / StopCore`；有设备模式或参数限制时覆盖 `ValidateConfiguration`，直接写判断并在配置时拒绝无效输入。比如 2602B 直接校验触发线只能是 1–14。未核实的电流、电压和脉宽极限不猜测，业务候选量程也不能代替硬件极限。

`HardwareModelCatalog` 只扫描明确提供的程序集，读取型号特性并校验精确的公共 `InstrumentOption` 构造入口。目录离线读取可选物理通道数，型号选择和自动注册仍支持路数待确认的源表。

应用的 `HardwareDriverRegistry.CreateBuiltIn()` 据此自动注册所有源表，包括三个 PSS 型号；首次设备租用时才创建驱动，同连接复用，重连重建。扩展宿主调用 `RegisterModels(HardwareModelCatalog.Discover(...))`。无需为每个型号手工登记工厂或 Prism 服务。

`CommunicationFactory.Create(option)` 负责通信创建。特殊宿主可派生 `InstrumentOption` 并实现 `CreateCommunication()`；运行时的 `BorrowedInstrumentOption` 通过该入口借用已有连接，转发真实默认超时、物理锁、状态和故障。连接只由运行时关闭、释放；整机独占租约仍是流程执行边界。

硬件页的档位配置独立保留：候选数据在 `Models/SourceRanges.cs`，单位换算在 `Units/UnitCatalog.cs`。目录保留现有 Keithley 候选及其版本；需要给新型号预置候选时，在该文件维护档位数据并在目录中关联，这不影响自动注册驱动。所有既有 Keithley 业务档位仍未验证，只有通道和协议经实机确认后才可标记 `Verified=true`。详细接入见 [设备与流程开发指南](../docs/工位设备与流程开发指南.md)。

## 构建与验收

```powershell
dotnet build Instrument/Instrument.csproj
dotnet build BarChip.Hardware/BarChip.Hardware.csproj
dotnet build BarChip.Flow/BarChip.Flow.csproj
dotnet build BarChip.App/BarChip.App.csproj
```

回归程序放在仓库外，验证后删除，不在解决方案内新增测试项目。自动回归覆盖分段、多行、CRLF、空白、定长字节、原生消息边界、超时和迟到响应隔离、总预算、取消、运行冲突、四种输出/扫描组合、虚拟 4 / 8 通道、有符号数据、DMM 组合事务、自动注册、借用连接、整机租约、重连与释放。

实际 PSS 指令与通道规格、COM / VISA 收发及 Keithley 脉冲/扫描时序另行实机验收。本阶段不扩展硬件配置页面，不修改运动控制协议，也未将 LIV 等生产动作接入完整测试算法。
