# Instrument

> 本文档为简要概述；完整的类库架构、全部属性与形参字典、通道能力接口、扩展方法详解、安全关断机制及 9 个实战接入案例，请查阅 **[源表与万用表编程手册](源表与万用表编程手册.md)**。

通用 TCP/COM 通信与 `InstrumentBase` 位于 [BarChip.Hardware.Core](../BarChip.Hardware.Core/README.md) 的 `BarChip.Hardware.Core.Implements` 命名空间，`ICommunication` 与通用连接配置位于 `BarChip.Hardware.Core.Interfaces`；GPIB / VXI-11 所需的 `VisaOption` 位于独立扩展库 [BarChip.Hardware.Visa](../BarChip.Hardware.Visa/README.md)。生产 Action 通过[工位设备租约](../PROJECT_GUIDE.md#122-从工位取得真实仪表)取得 `ISourceMeter`，也可使用 `SourceMeterFactory` / `DigitalMultimeterFactory` 独立创建调用。

仪器类库提供原始命令、源表通道、TSP 脚本和数字万用表测量。直接创建的仪器拥有连接；应用中的硬件运行时拥有连接，驱动只借用。驱动构造函数只保存配置和建立通道，不打开端口、不发送指令。

## 连接配置

| 配置类型 | 主要参数 | 通信实现 |
| --- | --- | --- |
| `LanOption` | `IpAddress`、`Port` | TCP |
| `SerialOption` | `PortName`、`BaudRate`、`DataBits`、`Parity`、`StopBits`、`Handshake` | Windows COM |
| `VisaOption` | `ResourceName` | VISA（位于 [BarChip.Hardware.Visa](../BarChip.Hardware.Visa/README.md)） |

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

SM13041、SM13042 和 SM13043 均可通过 `Channel(1)` 到 `Channel(4)` 取得物理通道身份。普赛斯公布的系列能力包括独立四路、脉冲源测、100 µs 最小输出脉宽、四象限、SCPI 与同步触发。三个型号的最大脉冲电流分别为 500 mA、1 A 和 5 A，具体工作区间取决于型号、量程及负载。各通道目前只公开身份，型号地址、输出保护、测量、缓冲区和触发指令以厂家编程手册为准。握有手册时，可用现有 `Execute` / `Query` 调试协议。参见[普赛斯 SM1304X 产品规格](https://www.whprecise.com/guang_ejcate_list/1128736670121054208-6-6.html)。

### VISA（GPIB / VXI-11 / USB-TMC）

```csharp
using BarChip.Hardware.Visa;
using Instrument.Implements;

// GPIB 示例
using var gpibSource = new Keithley2602B(VisaOption.FromGpib(address: 26));
gpibSource.Open();

// USB-TMC 示例（Keithley 2600B 后面板 USB-B 接口）
using var usbSource = new Keithley2602B(VisaOption.FromUsb("0x05E6", "0x2602", "1234567"));
usbSource.Open();
await usbSource.InitializeAsync(); // Keithley2600BSourceMeterBase 会自动下发 localnode.prompts = 0

// 扫描在线 USB-TMC 设备
var onlineUsb = VisaResourceDiscovery.FindUsbTmcResources();
```

ASRL INSTR 对应 Serial，TCPIP SOCKET 对应 TCP，GPIB INSTR 对应 GPIB，TCPIP INSTR 对应 VXI-11，USB INSTR 对应 USB-TMC。需要设置 COM 波特率时直接使用 `SerialOption`。VISA 需要机器上安装对应运行环境（如 NI-VISA 或 Keysight IO Libraries）。
- Keithley 2600B 系列通过 `SourceMeterFactory.CreateTcp(..., port: 5025)` 创建 TCP 连接时，会自动启用 **5030 Dead Socket Termination（DST）** 端口；若主端口因历史会话异常断连而被占用，底层会先向 5030 端口发起一次短连接触发仪器释放僵死 Socket 后再重试。
- 通过 VISA 连接时，`SupportsDeviceClear` 为 `true`，可调用 `ClearDeviceAsync()` 执行硬件带外清除（`viClear`）并清空本机残留接收缓冲。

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

## 源表通道能力

`ISourceMeter.Channel(int)` 按从 1 开始的物理编号取通道，`Channel(string)` 接受驱动声明的通道名。2602B 的 1 对应 A（`smua`），2 对应 B（`smub`）。`ISmuChannel` 提供 `PhysicalNumber` 和 `Name`，具体操作由[通道能力接口](Interfaces/SmuChannelCapabilities.cs)公开。

| 能力 | 操作 |
|---|---|
| `IDcSourceChannel` | `EnableOutput(level, source)` 加直流偏置，`DisableOutput()` 关闭并确认。 |
| `ISmuPointMeasurementChannel` | `Measure(settings, options)` 读取一次新的 I/V，保持当前输出状态。 |
| `IPulsedSourceChannel` | `EnablePulseOutput(settings)` 开启重复脉冲，`ReadPulseSample(options)` 取最新缓冲样本，结束时调用 `DisableOutput()`。 |
| `ISmuSweepChannel` | `RunSweep(settings, options)` 执行有限线性扫描，读回测点并确认关断。 |
| `ISmuFastPulseChannel` | `RunFastPulseSweep(settings, options)` 使用 2601B-PULSE 的专用硬件执行有限电流脉冲扫描。 |

```csharp
using BarChip.Hardware.Core.Interfaces;
using Instrument;
using Instrument.Interfaces;
using Instrument.Models;

await using var smu = SourceMeterFactory.CreateTcp(SourceMeterModel.Keithley2602B, "192.168.1.10", 5025);
await smu.OpenAsync();
var channel = smu.Channel(1);
// 安全直流测量：恒流 1 mA（限压 5 V）测电压后自动确认关断输出
var reading = await channel.MeasureVoltageAtCurrentAsync(0.001, 5.0);
Console.WriteLine(reading.VoltageVolts);
```

- `SmuSourceSettings` 保存源模式、保护限值和可选源量程。电流源用 A 设值、V 限压，电压源用 V 设值、A 限流。`SmuMeasurementSettings` 保存测量量程、NPLC 和 `TimeSpan` 采样延时。`SmuReading` 直接返回有符号的 A/V。
- `SmuPulseSettings` 保存脉宽和周期。`SmuSweepSettings` 保存扫描端点、点数、点间隔和可选脉宽，点数包含两个端点。扫描返回包含设定值和 `SmuReading` 的测点。扫描启动和读回共用 `CommandOptions` 预算，关断使用独立的默认通信预算。
- 一台 2602B 的固定直流通道可同时输出，另一通道也可执行单点测量。脉冲和扫描独占整机触发资源，通道运行期间整机拒绝无关的原始命令。
- `IsOutputOffConfirmed` 从 `false` 开始，每次尝试加电时重置。驱动收到关断确认后才设为 `true`，未能确认时会话进入故障状态。

Action 可使用 [SourceMeterMeasurements](../BarChip.Flow/Measurements/SourceMeterMeasurements.cs) 完成固定点采样，或让直流偏置持续到自定义采集完成。它在关断失败时保留主异常和关断异常。触发时序、脉冲精度和硬件行为需要实机验收。

### 2601B-PULSE 专用快沿脉冲

| 型号 | 工位物理通道 | 扫描入口 |
|---|---|---|
| Keithley 2601B | 1 → A / `smua` | `RunSweep` |
| Keithley 2602B | 1 → A / `smua`、2 → B / `smub` | `RunSweep` |
| Keithley 2601B-PULSE | 1 → A / `smua` | `RunSweep`、`RunFastPulseSweep` |

`SmuFastPulseSettings` 使用 A、V 和 `TimeSpan`，分别设置脉冲电流、脉宽、周期、源测共用电流量程、电压采样量程、Sense 与 Force 电压保护、采样延时和积分窗口。专用 Pulser 只输出电流脉冲，支持 1、5、10 A 电流量程和 5、10 V 电压量程。驱动接收下至 10 µs 的脉宽，端点相同可运行单个脉冲。电流范围、负载、温度和占空比共同决定实际可用工作区间。驱动读取保护跳闸和仪表错误状态，校对两个 I/V 缓冲区后返回，并在收尾时恢复常规源模式。

### 源表与数字万用表硬件同步

1. 将采集表设为 SCPI 模式。DMM6500 使用背板 `EXT TRIG IN` 或通讯卡的数字输入 1–6。DMM7512 每个模块使用自己的背板 `EXT TRIG IN/OUT` 或前面板数字输入 1–6。源表用 `SmuTriggerSettings.OutputLines` 指定实际接线的数字输出。按设备手册接好触发线和参考地，确认下降沿和电平，再连接模拟测量输入。
2. Action 一次租用源表及所有采集模块。`SynchronizedSmuMeasurements` 设置各模块的固定量程、采样率、每触发样本数和采样延时，并等待各自的触发模型进入 `WAITING`。双模块采集可给两个模块分别接入同一次扫描的逐点触发信号。
3. 源表硬件按点发送低有效数字脉冲。采集表每检测到一个下降沿，就采一组电压或电流。`RunSweep` 用于 2601B、2602B 和 2601B-PULSE 的常规时序，`RunFastPulseSweep` 用于 2601B-PULSE 的专用脉冲时序。
4. 按触发顺序匹配两台设备的缓冲区。DMM 数据包含本机相对时间，源表点包含设定值和本机 I/V。超时、取消、触发溢出和采样数量不符均以异常退出。DMM 使用 `defbuffer2`，每轮清空该缓冲区。关断和中止使用独立通信预算。

若要在 10 µs 脉内采样，实机需测量从事件到模拟脉冲、DMM 输入和首个采样的延迟，确认整组样本落入所需窗口。数字边沿只负责硬件同步，外部触发延迟、脉冲稳定时间和 NPLC 积分分别计算。

手册依据为 Keithley《Series 2600B System SourceMeter Instrument Reference Manual》（2600BS-901-01F）、《Model 2601B-PULSE System SourceMeter Instrument Reference Manual》（2601B-PULSE-901-01A，第 4、6、11 节）、《DMM6500 6½-Digit Multimeter Reference Manual》（DMM6500-901-01A，第 9、13 节），以及普赛斯官网《SM系列多通道源表》规格。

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

### Keithley DMM7512 双模块数字万用表

DMM7512 同一机箱内装有两个独立采集模块，各有一个 IP、测量输入、触发模型和缓冲区。单模块数字化采样率最高 1 MS/s，电流测量量程最高 3 A。出厂默认使用 TSP，使用本驱动时需分别通过两个模块的网页虚拟面板切换到 SCPI。

硬件页按「数字万用表 → Keithley DMM7512」添加一台机箱，在右侧通信配置填写两个模块的 IP。两个模块共用连接协议、TCP 端口或 VXI-11 仪器名，以及通信超时。机箱连接成功后，两个模块各有一条会话，可在工位分别绑定不同的 Key。Action 可以只申请其中一个模块，也可在同一次申请中租用两个模块和源表。

独立应用可以用 `KeithleyDmm7512Module` 直连单个 IP，或通过 `KeithleyDmm7512` 管理两个连接。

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

双模块宿主的点测结果来源分别为 `module1`、`module2`。两个模块都支持 `ITriggeredDigitizer`，可在一次扫描中分别采电压和电流，或各采一路独立信号。结果按触发点对齐，每个模块保留自己的相对时间。第二模块构造失败释放第一模块，第二模块打开失败关闭第一模块。硬件和协议依据见 [DMM7512 仪表说明](https://download.tek.com/manual/071357601_DMM7512_Instrument_Instuctions_Oct_2018.pdf)及 [DMM7510 程控参考手册](https://download.tek.com/manual/DMM7510-901-01C_Sept_2019_Ref.pdf)。

## 创建通道和自动注册

`HardwareModelAttribute` 声明稳定 ID、显示名、`SupportedConnectionModes` 和可选的 `PhysicalChannelCount`。型号确认物理路数后可以声明该数值，供硬件页离线显示。驱动构造函数为支持通用测量的实际通道创建对象。以下是 Keithley 的实际结构：

```csharp
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Metadata;

namespace Instrument.Implements;

[HardwareModel("keithley.2602b", "Keithley 2602B", PhysicalChannelCount = 2,
    SupportedConnectionModes =
    [
        InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial,
        InstrumentConnectionMode.Gpib, InstrumentConnectionMode.Vxi11, InstrumentConnectionMode.UsbTmc
    ])]
public sealed class Keithley2602B : Keithley2600BSourceMeterBase
{
    public Keithley2602B(InstrumentOption options) : base(options)
    {
        ChannelA = new TspSmuChannel(this, 1, "a", "smua");
        ChannelB = new TspSmuChannel(this, 2, "b", "smub");
        RegisterChannel(ChannelA);
        RegisterChannel(ChannelB);
    }

    public TspSmuChannel ChannelA { get; }
    public TspSmuChannel ChannelB { get; }
}
```

`ChannelCount` 返回已创建的通道数量。编号可稀疏，取通道时直接使用 `Channel(physicalNumber)`。型号只需展示物理路数时，声明 `PhysicalChannelCount` 即可。协议和编号规则一致的多路型号可以循环注册通道。注册时检查编号、名称、协议地址和所属仪器。

通道继承 `SmuChannel`，构造时传入仪器、物理编号、名称和协议地址。按型号实现已接入的能力接口，在发送命令前校验参数。例如 2602B 支持 1–14 号数字触发线。加电通过基类登记关断操作，关断操作应查询并验证实际输出状态。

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

PSS 的通道命令和型号工作区间待厂家编程手册。Keithley 脉冲、扫描及 DMM6500 同步需要按接线和产品负载完成实机验收。工位通过已有绑定界面添加数字万用表，当前 LIV 演示仍使用模拟数据。
