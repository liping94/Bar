# Instrument

`Instrument` 封装仪器连接生命周期、原始命令入口和具体型号能力。通用层只负责通信和单条命令执行；源表能力、TSP 脚本能力和 DMM 测量能力分别由具体类型提供。

## Architecture

- `IInstrument`：通用连接生命周期，包含 `Open()`、`Close()`、`IsConnected` 和原始 `Commands`。
- `ISourceMeter`：源表接口，继承 `IInstrument`，提供固定通道集合与通道查找。
- `IDigitalMultimeter`：数字万用表接口，继承 `IInstrument`，提供基础直流测量与错误队列查询。
- `InstrumentBase`：只管理连接、串行化、释放和单条命令执行。
- `Keithley2602B`：TSP 双通道源表，固定暴露 `ChannelA`/`ChannelB`。
- `KeithleyDmm6500`：SCPI DMM，支持直流电压、直流电流、二线电阻、四线电阻。
- `KeithleyDmm7512`：两个独立 DMM 模块的组合对象，暴露 `Module1`/`Module2`，不暴露单一 `Commands`。

TCP 配置必须显式提供端口。命令终止符由仪器层统一追加，通信层不会再额外追加换行。

## Raw Commands

所有单体仪器都可以通过 `Commands` 发送原始命令：

```csharp
using Instrument.Implements;
using Instrument.Interfaces;

using var dmm = new KeithleyDmm6500(new InstrumentOptions
{
    CommunicationType = CommunicationType.Tcp,
    IpAddress = "192.168.1.20",
    Port = 5025,
    Timeout = 3000
});

dmm.Open();

dmm.Commands.Execute("*RST");
var idn = dmm.Commands.Query("*IDN?");
```

## Keithley 2602B

```csharp
using Instrument.Implements;
using Instrument.Interfaces;
using Instrument.Models;

using var smu = new Keithley2602B(new InstrumentOptions
{
    CommunicationType = CommunicationType.Tcp,
    IpAddress = "192.168.1.10",
    Port = 2025,
    Timeout = 3000
});

smu.Open();

var idn = smu.Commands.Query("*IDN?");
smu.ChannelA.DisableOutput();

var options = new DirectCurOutPulseOption
{
    DcCurVal = 12.3,
    VoltageLimit = 5,
    PulseWidth = 25,
    PulsePeriod = 50,
    SourceTimerIndex = 1,
    MeasureTimerIndex = 2,
    EndPulseTimerIndex = 3
};

smu.ChannelA.DirectCurOutPulseOrDc(options);
```

2602B 固定通道映射：

```text
Channel("a") / ChannelA -> smua
Channel("b") / ChannelB -> smub
```

## Keithley DMM6500

```csharp
using Instrument.Implements;
using Instrument.Interfaces;

using var dmm = new KeithleyDmm6500(new InstrumentOptions
{
    CommunicationType = CommunicationType.Tcp,
    IpAddress = "192.168.1.20",
    Port = 5025,
    Timeout = 3000
});

dmm.Open();

var voltage = dmm.MeasureDcVoltage(range: null, nplc: 1);
var current = dmm.MeasureDcCurrent(range: 0.01);
var resistance = dmm.MeasureResistance();
var fourWire = dmm.MeasureFourWireResistance(range: 1000, nplc: 0.1);
var error = dmm.GetNextError();
```

DMM 参数规则：

- `range: null` 发送自动量程命令。
- `nplc: null` 不改变仪器当前 NPLC 设置。
- 显式 `range` 和 `nplc` 必须是有限正数。
- 返回值使用通用 `Measurement`；DMM6500 的 `Channel` 为 `dmm6500`。

## Keithley DMM7512

DMM7512 按两个独立模块、两个独立连接配置建模：

```csharp
using Instrument.Implements;
using Instrument.Interfaces;

var module1 = new InstrumentOptions
{
    CommunicationType = CommunicationType.Tcp,
    IpAddress = "192.168.1.31",
    Port = 5025,
    Timeout = 3000
};

var module2 = new InstrumentOptions
{
    CommunicationType = CommunicationType.Tcp,
    IpAddress = "192.168.1.32",
    Port = 5025,
    Timeout = 3000
};

using var dmm7512 = new KeithleyDmm7512(module1, module2);
dmm7512.Open();

var module1Voltage = dmm7512.Module1.MeasureDcVoltage();
var module2Current = dmm7512.Module2.MeasureDcCurrent(range: 0.1, nplc: 1);
```

`Measurement.Channel` 分别为 `module1` 和 `module2`。如果第二个模块打开失败，组合对象会关闭已经打开的第一个模块。

## VISA

VISA 连接使用完整资源名：

```csharp
using var dmm = new KeithleyDmm6500(new InstrumentOptions
{
    CommunicationType = CommunicationType.Visa,
    VisaResourceName = "TCPIP0::192.168.1.20::inst0::INSTR",
    Timeout = 3000
});
```

## Build And Test

```powershell
dotnet build D:\git\Bar\Instrument\Instrument.csproj --no-restore
dotnet run --project D:\git\Bar\Instrument.Tests\Instrument.Tests.csproj --no-restore
```

有实体设备时，建议补做 `*IDN?`、直流电压、直流电流、二线电阻和四线电阻的联机验收。


## 型号与档位配置的应用接入

型号发现入口为 Metadata/InstrumentModelCatalog.cs，档位能力及用户配置在 Models/SourceRanges.cs，物理量和精确单位换算集中在 Units/UnitCatalog.cs。视图层保存设备键、型号、档位 ID 和能力版本，在源表替换时同步全部工位条件，并在执行前校验档位能力。档位单位等值匹配与曲线的 SourceKey 是不同机制，详见 [综合技术说明](../PROJECT_GUIDE.md)。测试命令为 dotnet run --project Instrument.Tests。
