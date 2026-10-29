# Instrument

仪器类库封装连接生命周期、原始命令、源表通道、TSP 脚本和数字万用表测量。每个单体仪器只有一个构造入口：传入 `InstrumentOption` 的具体类型，然后调用 `Open()`。离开 `using` 作用域会释放仪器及其通信对象。

## 连接配置

| 配置类型 | 主要参数 | 通信实现 |
| --- | --- | --- |
| `LanOption` | `IpAddress`、`Port` | TCP Socket |
| `SerialOption` | `PortName`、`BaudRate`、`DataBits`、`Parity`、`StopBits`、`Handshake` | Windows COM 直连 |
| `VisaOption` | `ResourceName` | VISA 资源 |

公共基类 `InstrumentOption` 提供 `Timeout`（默认 3000 ms）和只读的 `ConnectionMode`。连接接口由配置类型决定；VISA 根据完整资源名确定接口。工厂通过配置类型创建通信对象，不用额外指定通信实现枚举。

### PSS 13041：网口

```csharp
using Instrument.Implements;
using Instrument.Interfaces;

using var source = new Pss13041(new LanOption
{
    IpAddress = "192.168.1.100",
    Port = 5025, // 填写设备实际通信端口
    Timeout = 3000
});
source.Open();
```

### PSS 13041：COM 串口

```csharp
using System.IO.Ports;
using Instrument.Implements;
using Instrument.Interfaces;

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

// 使用 source.Commands.Execute(...) 发送设备手册规定的命令；
// 使用 source.Commands.Query(...) 查询并读取响应。
```

串口默认 9600 / 8N1、无流控、ASCII 编码、LF 响应结束符。校验位、停止位和流控使用 `System.IO.Ports` 的枚举，RTS/CTS 对应 `Handshake.RequestToSend`。`SerialOption` 的参数与设备设置必须一致。

13042、13043 使用同样的配置类型。三个 PSS 型号已声明 TCP 和 Serial 接口，目前仅实现连接和原始命令入口，源表测量、通道和协议档位仍待接入。

### VISA

```csharp
using var source = new Keithley2602B(new VisaOption
{
    ResourceName = "GPIB0::1::INSTR",
    Timeout = 3000
});
source.Open();
```

`VisaOption` 使用完整资源名。ASRL INSTR 对应 Serial，TCPIP SOCKET 对应 TCP，GPIB INSTR 对应 GPIB，TCPIP INSTR 对应 VXI-11。需要配置 COM 波特率等参数时直接使用 `SerialOption`。VISA 连接需要相应运行环境。

## 设备功能

- `IInstrument`：`Open()`、`Close()`、`IsConnected`、`Commands`。
- `ISourceMeter`：源表通道集合和通道查找。
- `IDigitalMultimeter`：直流电压、电流、电阻测量和错误队列查询。
- `InstrumentBase`：统一命令执行、查询串行化和释放。
- `Keithley2602B`：TSP 双通道源表，`ChannelA` / `Channel("a")` 对应 `smua`，`ChannelB` / `Channel("b")` 对应 `smub`。

```csharp
using var smu = new Keithley2602B(new LanOption
{
    IpAddress = "192.168.1.10",
    Port = 2025
});
smu.Open();
var identity = smu.Commands.Query("*IDN?");
smu.ChannelA.DisableOutput();
```

```csharp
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

DMM 测量中 `range: null` 使用自动量程，`nplc: null` 保留仪器设置；显式范围和 NPLC 必须是有限正数。DMM6500 的结果通道标识为 `dmm6500`。

DMM7512 由两个独立连接的模块组成，构造时分别传配置：

```csharp
using var dmm = new KeithleyDmm7512(
    new LanOption { IpAddress = "192.168.1.31", Port = 5025 },
    new LanOption { IpAddress = "192.168.1.32", Port = 5025 });
dmm.Open();
var voltage = dmm.Module1.MeasureDcVoltage();
var current = dmm.Module2.MeasureDcCurrent();
```

两个模块的结果通道分别为 `module1`、`module2`。第二模块构造失败会释放第一模块；第二模块打开失败会关闭第一模块。

## 型号声明与扩展

`InstrumentModelAttribute` 定义稳定 ID、显示名、说明、`SupportedConnectionModes` 和可选的量程能力提供器。目录只按稳定 ID 查找，页面、保存和连接共用型号的接口声明。新增目录型号必须声明非空的连接接口集合。

```csharp
[InstrumentModel("pss.13041", "PSS 13041", "驱动说明",
    SupportedConnectionModes = new[] { InstrumentConnectionMode.Tcp, InstrumentConnectionMode.Serial })]
```

仪器构造时先检查配置的接口是否符合型号声明，再创建通信对象；构造本身不占用端口。命令结束符由仪器层统一追加，通信层原样发送，避免双换行。串口查询使用同一把锁发送和接收，防止响应被另一次查询取走。

`CommunicationFactory.Create(option)` 提供独立通信创建入口。特殊宿主可派生 `InstrumentOption`，实现 `ConnectionMode` 和 `CreateCommunication()`；应用运行时的内部 `BorrowedInstrumentOption` 通过这条路径复用已打开的借用会话。源表类始终使用同一个配置构造函数，不另设通信对象构造入口。

量程声明与连接能力分开维护：量程能力在 `Models/SourceRanges.cs`，物理量和单位换算在 `Units/UnitCatalog.cs`。视图保存设备 ID、型号 ID、档位 ID 和能力版本，并在执行前校验档位能力。详细应用链路见 [综合技术说明](../PROJECT_GUIDE.md)。

## 构建与验收

```powershell
dotnet build Instrument/Instrument.csproj
dotnet build BarChip.App/BarChip.App.csproj
```

临时回归程序放在仓库外，验证后删除。检查配置类型选择、参数和型号校验、WPF 绑定、TCP 分段响应、共享连接的租用和释放。COM 联机验收使用实际设备或虚拟串口对，覆盖收发、超时、占用和关闭后重连，并按设备手册确认指令及默认参数。
