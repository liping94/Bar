# Spectrometer

> 本文档为快速入门说明；完整的类库架构、全部属性与形参字典、扩展方法详解、异常规范及 8 个实战接入案例，请查阅 **[光谱仪编程手册](光谱仪编程手册.md)**。

面向光通信与激光器测试的 .NET 光谱仪驱动类库。基于 `BarChip.Hardware.Core` 的会话事务模型，以纯 C# 发送设备命令，提供 **单次全自动扫描**、**分步并发扫描控制**、**A 轨迹读取**、**DFB / FP 分析**、**能力自描述** 与 **故障重连**，既可直接集成到任意外部 .NET 项目，也可通过 `HardwareModelAttribute` 自动接入 `BarChip` 测试系统。

## 支持型号与接口

| 型号 | 枚举 (`SpectrometerModel`) | 稳定 ID | 连接方式 |
| --- | --- | --- | --- |
| Yokogawa AQ6360 / AQ6370 / B / C / D / E | `Aq6370` | `spectrometer.aq6370` | LAN (TCP Socket)、GPIB、VXI-11 |
| CY6362D | `Cy6362D` | `spectrometer.cy6362d` | LAN (TCP Socket)、GPIB、VXI-11 |
| 德力 AE8X / AE8500 / AE8600 | `Ae8600` | `spectrometer.ae8600` | LAN (TCP Socket)、GPIB |
| Anritsu MS9740 / A / B | `Ms9740` | `spectrometer.ms9740` | GPIB、VXI-11 |

---

## 独立使用指南（外部项目接入）

### 1. 引用程序集 / 项目依赖

根据你使用的通信方式选择需要引用的库：

| 使用场景 | 需要引用的项目 / DLL | 前置环境 |
| --- | --- | --- |
| 仅使用 TCP/LAN（AQ6370 / CY6362D / AE8600） | `Spectrometer` + `BarChip.Hardware.Core` | 无额外驱动依赖 |
| 使用 GPIB / VXI-11（含 MS9740） | `Spectrometer` + `BarChip.Hardware.Core` + `BarChip.Hardware.Visa` | 本机需安装 NI-VISA 运行时 |
| 对接自有传输层 / Keysight VISA / 测试替身 | `Spectrometer` + `BarChip.Hardware.Core` | 使用 `CustomCommunicationOption` 注入 `ICommunication` |

---

### 2. 选择连接方式与初始化

`ISpectrometer` 支持的连接方式由型号硬件能力决定（不可由调用方修改），但**当前实例实际采用哪种连接方式**完全由你传入的 `InstrumentOption` 配置对象决定。驱动构造时会立即校验所选连接方式是否在型号支持的 `SupportedConnectionModes` 内，不支持则直接抛出 `ArgumentException`。

#### 连接配置类型与 `InstrumentConnectionMode` 对照表

| 目标连接方式 (`ConnectionMode`) | 应传入的配置对象 / 快捷方法 | 适用型号 | 说明 |
| --- | --- | --- | --- |
| `InstrumentConnectionMode.Tcp` | `new LanOption { IpAddress = ..., Port = ... }` 或 `SpectrometerFactory.CreateTcp(...)` | `Aq6370`、`Cy6362D`、`Ae8600` | 原生 TCP Socket（网口匿名登录端口，默认构造需指定端口号） |
| `InstrumentConnectionMode.Gpib` | `VisaOption.FromGpib(address, board)` 或 `new VisaOption { ResourceName = "GPIB0::1::INSTR" }` | 全部 4 个型号 | 走 `BarChip.Hardware.Visa`（NI-VISA） |
| `InstrumentConnectionMode.Vxi11` | `VisaOption.FromVxi11(ip)` 或 `new VisaOption { ResourceName = "TCPIP0::192.168.1.10::inst0::INSTR" }` | `Aq6370`、`Cy6362D`、`Ms9740` | 网口 VXI-11 协议，同样通过 `VisaOption` 承载（注：C++ 版中的 MS9740 网口即此模式） |
| 任意显式指定 | `new CustomCommunicationOption(mode, ...)` | 取决于构造时传入的 `mode` | 用于自研传输层、Keysight VISA 或测试替身 |

#### 初始化前查询支持的连接方式 & 初始化后读取当前连接方式

```csharp
using BarChip.Hardware.Core.Interfaces;
using Spectrometer;
using Spectrometer.Enums;

// 1. 创建实例前：查询某型号支持哪些连接方式（例如用来禁用 UI 上不支持的选项）
var supportedModes = SpectrometerFactory
    .GetCapabilities(SpectrometerModel.Ms9740)
    .SupportedConnectionModes;
Console.WriteLine($"MS9740 支持接口: {string.Join(", ", supportedModes)}"); // 输出: Gpib, Vxi11

// 判断特定型号是否支持 TCP
bool supportsTcp = supportedModes.Contains(InstrumentConnectionMode.Tcp); // false
```

#### 按不同连接方式创建、打开并初始化（三种方式对比）

```csharp
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Visa;
using Spectrometer;
using Spectrometer.Enums;
using Spectrometer.Interfaces;

// 方式 1：指定 TCP Socket 连接并初始化（适用于 AQ6370 / CY6362D / AE8600）
InstrumentOption tcpOption = new LanOption
{
    IpAddress = "192.168.1.100",
    Port = 10001,
    Timeout = 3000,
    ConnectTimeout = 5000
};

// 方式 2：指定 GPIB 连接并初始化（适用于全部 4 个型号）
InstrumentOption gpibOption = VisaOption.FromGpib(address: 1, board: 0, timeoutMs: 3000);

// 方式 3：指定 VXI-11 网口连接并初始化（适用于 AQ6370 / CY6362D / MS9740）
InstrumentOption vxiOption = VisaOption.FromVxi11("192.168.1.101", instrumentName: "inst0", timeoutMs: 3000);

// 也可根据运行时配置动态切换连接方式
InstrumentConnectionMode selectedMode = InstrumentConnectionMode.Vxi11;
InstrumentOption activeOption = selectedMode switch
{
    InstrumentConnectionMode.Tcp => tcpOption,
    InstrumentConnectionMode.Gpib => gpibOption,
    InstrumentConnectionMode.Vxi11 => vxiOption,
    _ => throw new NotSupportedException($"未配置的连接方式: {selectedMode}")
};

await using ISpectrometer osa = SpectrometerFactory.Create(SpectrometerModel.Aq6370, activeOption);

// 1. 打开物理连接（不发送设备命令）
await osa.OpenAsync();

// 2. 提前显式执行握手、*IDN? 型号核对与数据格式初始化（若省略，首次 SweepAsync/ReadSpectrumAsync 时也会自动执行）
await osa.InitializeAsync();

// 3. 创建后读取当前连接方式、支持列表及设备身份
Console.WriteLine($"当前连接方式: {osa.ConnectionMode}");
Console.WriteLine($"型号支持接口: {string.Join(", ", osa.Capabilities.SupportedConnectionModes)}");
Console.WriteLine($"设备身份信息: {osa.Identity}");
```

---

### 3. 快速开始（TCP 一键自动扫描）

```csharp
using BarChip.Hardware.Core.Interfaces;
using Spectrometer;
using Spectrometer.Enums;
using Spectrometer.Models;

// 1. 通过工厂创建指定型号（或使用 ConnectAndDetectAsync 自动探测 *IDN?）
await using var osa = SpectrometerFactory.CreateTcp(
    SpectrometerModel.Aq6370,
    ipAddress: "192.168.1.100",
    port: 10001,
    timeoutMs: 3000);

// 2. 可选：挂接 SCPI 收发日志，便于联调与排障
osa.TraceHandler = evt =>
    Console.WriteLine($"[{evt.Timestamp:HH:mm:ss.fff}] {evt.Direction} ({evt.Duration.TotalMilliseconds:F1}ms): {evt.Content}");

// 3. 打开连接并执行一次扫描（默认自带 60s 总超时与 DFB 分析）
await osa.OpenAsync();
var measurement = await osa.SweepAsync(new SpectrumSweepSettings
{
    CenterWavelengthNm = 1550,
    SpanNm = 20,
    ResolutionNm = 0.05,
    Sensitivity = SpectrumSensitivity.Mid,
    Analysis = new SpectrumAnalysisSettings
    {
        Mode = SpectrumAnalysisMode.Dfb,
        WidthThresholdDb = 20,
        SmsrMaskNm = 0.5
    }
});

Console.WriteLine($"设备身份: {osa.Identity}");
Console.WriteLine($"峰值波长: {measurement.Analysis?.PeakWavelengthNm:F3} nm");
Console.WriteLine($"峰值功率: {measurement.Analysis?.PeakPowerDbm:F2} dBm");
Console.WriteLine($"左/右边模抑制比: {measurement.Analysis?.LeftSmsrDb:F2} / {measurement.Analysis?.RightSmsrDb:F2} dB");
Console.WriteLine($"轨迹点数: {measurement.Trace.WavelengthsNm.Count}");
```

---

### 4. 使用 GPIB / VXI-11（MS9740 或网口 VISA）

需要通过 GPIB 或 VXI-11 连接时，引用 `BarChip.Hardware.Visa` 并使用 `VisaOption`：

```csharp
using BarChip.Hardware.Visa;
using Spectrometer;
using Spectrometer.Enums;
using Spectrometer.Models;

// GPIB 连接 MS9740A（也可用 VisaOption.FromVxi11("192.168.1.101")）
var option = VisaOption.FromGpib(address: 1, board: 0, timeoutMs: 3000);

await using var osa = SpectrometerFactory.Create(SpectrometerModel.Ms9740, option);
await osa.OpenAsync();

var result = await osa.SweepAsync(new SpectrumSweepSettings
{
    StartWavelengthNm = 1540,
    StopWavelengthNm = 1560,
    ResolutionNm = 0.03,
    SampleCount = 1001,
    VideoBandwidthHz = 1000,
    SmoothingPoints = 0,
    Analysis = new SpectrumAnalysisSettings
    {
        Mode = SpectrumAnalysisMode.Dfb,
        WidthThresholdDb = 20,
        SmsrSearchResolutionDb = 0.5
    }
});
```

---

### 5. 自动探测未知设备型号（`ConnectAndDetectAsync`）

```csharp
using BarChip.Hardware.Core.Interfaces;
using Spectrometer;

var option = new LanOption { IpAddress = "192.168.1.100", Port = 10001, Timeout = 3000 };

// 自动执行握手 -> 查询 *IDN? -> 匹配型号 -> 完成格式初始化
await using var osa = await SpectrometerFactory.ConnectAndDetectAsync(
    option,
    traceHandler: e => Console.WriteLine($"{e.Direction}: {e.Content}"));

Console.WriteLine($"已识别并初始化: {osa.Capabilities.DisplayName} ({osa.Identity})");
```

---

### 6. 查询型号能力（`Capabilities`）与当前连接方式

调用前可直接读取 `osa.Capabilities` 或 `SpectrometerFactory.GetCapabilities(model)`，无需通过异常试错；创建实例后可通过 `osa.ConnectionMode` 读取当前连接方式：

```csharp
var cap = osa.Capabilities;
Console.WriteLine($"当前连接方式: {osa.ConnectionMode}");
Console.WriteLine($"支持连接方式: {string.Join(", ", cap.SupportedConnectionModes)}");
Console.WriteLine($"分辨率档位: {string.Join(", ", cap.SupportedResolutions)} nm");
Console.WriteLine($"使用灵敏度枚举: {cap.SupportedSensitivities.Count > 0}");
Console.WriteLine($"使用视频带宽(VBW): {cap.SupportedVideoBandwidthsHz.Count > 0}");
Console.WriteLine($"支持自动点数: {cap.SupportsAutoSampleCount}");
Console.WriteLine($"SMSR Mask(nm): {cap.UsesSmsrMask}, SearchRes(dB): {cap.UsesSmsrSearchResolutionDb}");
```

---

### 7. 逐点测试与增量改参（扩展方法）

实际多点测试中，**握手与 `*IDN?` 初始化在整条连接的首次操作时只执行一次**（由基类内部缓存 `_identity`），之后无论是调用 `ConfigureAsync` 还是 `SweepAsync`，都不会重复初始化。

对于“整批测试前配置一次公共参数（分辨率、灵敏度、点数等），随后每个测试点只修改中心波长 / Span”的场景，推荐直接使用 `Spectrometer.Interfaces` 命名空间自带的 `SpectrometerExtensions` 扩展方法：
- **核心接口保持精简**：`ISpectrometer` 只保留事务与核心能力，通用高频参数调节（波长窗口、分辨率、参考电平、采样点数、平均次数、灵敏度/VBW 等）通过扩展方法提供；若未来需要增加仅少数型号支持的硬件特性（如 AQ6370 自动清零或峰值保持），再按能力拆分为独立选配接口。
- **绝不意外覆盖分析模式**：直接 `new SpectrumSweepSettings { CenterWavelengthNm = 1551 }` 时，`Analysis` 默认值会是 DFB 分析；而 `SetCenterWavelengthAsync`、`SetSpanAsync`、`SetWavelengthWindowAsync` 等所有参数修改扩展方法内部均显式设置 `Analysis = null`，不会覆盖前一步已经配好的 FP / DFB 模式。

```csharp
using Spectrometer.Enums;
using Spectrometer.Interfaces;
using Spectrometer.Models;

// 1. 批次开始前：连接、初始化并配置一次公共采集参数（只执行一次）
await osa.OpenAsync();
await osa.InitializeAsync();
await osa.ConfigureAsync(new SpectrumSweepSettings
{
    ResolutionNm = 0.05,
    Sensitivity = SpectrumSensitivity.Mid,
    SampleCount = 1001,
    Analysis = SpectrumAnalysisSettings.FabryPerot(widthThresholdDb: 20)
});

// 2. 逐点测试：每个点仅下发不同的中心波长和 Span，不重发其他参数，也不会覆盖 FP 分析模式
var fpSettings = SpectrumAnalysisSettings.FabryPerot(widthThresholdDb: 20);
foreach (var centerWl in new[] { 1548.5, 1550.0, 1551.5 })
{
    // 单事务原子完成：仅修改中心波长和 Span -> 单次扫描 -> 读回曲线和 FP 分析
    var point = await osa.SweepWindowAsync(centerWl, spanNm: 10, analysis: fpSettings);
    Console.WriteLine($"设定 {centerWl} nm -> 实测峰值 {point.Analysis?.PeakWavelengthNm:F3} nm");
}

// 3. 也可以先分步增量修改单个参数，再直接按当前设备参数扫描
await osa.SetCenterWavelengthAsync(1552.0);
await osa.SetSpanAsync(20);
await osa.SetResolutionAsync(0.1);
var traceOnly = await osa.SweepTraceAsync(); // 沿用当前配置，仅采原始 A 轨迹

// 4. 沿用仪器当前全部设置直接扫描并读取分析（或传 SpectrumSweepSettings.KeepCurrent）
var currentMeasurement = await osa.SweepCurrentAsync(SpectrumAnalysisSettings.Dfb(widthThresholdDb: 20, smsrMaskNm: 0.5));
```

常用扩展方法分类：
- **波长窗口**：`SetCenterWavelengthAsync`、`SetSpanAsync`、`SetWavelengthWindowAsync`、`SetWavelengthRangeAsync`
- **常用采集参数**：`SetResolutionAsync`、`SetReferenceLevelAsync`、`SetLevelScaleAsync`、`SetSampleCountAsync`、`SetAverageCountAsync`、`SetSensitivityAsync`、`SetVideoBandwidthAsync`、`SetSweepSpeedAsync`、`SetMediumAsync`
- **单事务快捷扫描**：`SweepCurrentAsync`、`SweepWindowAsync`、`SweepRangeAsync`、`SweepTraceAsync`
- **分析模式与快捷读取**：`ConfigureAnalysisAsync`、`ReadDfbAnalysisAsync`、`ReadFabryPerotAnalysisAsync`

---

### 8. 分步控制扫描（并发控制外部器件）

需要在扫描期间切换光开关或控制源表偏置时，可将扫描拆分为“配置 → 启动 → 轮询/等待 → 读曲线与分析”：

```csharp
osa.SweepPollInterval = TimeSpan.FromMilliseconds(50);

await osa.ConfigureAsync(new SpectrumSweepSettings
{
    CenterWavelengthNm = 1310,
    SpanNm = 10,
    Analysis = null
});

await osa.StartSweepAsync();

// 在此期间可并行操作其他仪器或轮询状态
while (!await osa.IsSweepCompleteAsync())
{
    await Task.Delay(50);
}
// 或直接等待完成：await osa.WaitForSweepCompleteAsync();

var trace = await osa.ReadSpectrumAsync();
var fp = await osa.ReadAnalysisAsync(new SpectrumAnalysisSettings
{
    Mode = SpectrumAnalysisMode.FabryPerot,
    WidthThresholdDb = 20
});
```

---

### 9. 故障恢复、重连与自定义通信注入

- **故障重连**：若扫描超时或中途被取消导致会话进入 `CommunicationState.Faulted`，独立创建的实例可直接调用 `await osa.ReconnectAsync()` 重建底层连接并在下次操作自动重新完成握手与格式初始化。
- **复位与清状态**：`ResetAsync()` 发送 `*RST` 后会自动恢复本驱动要求的数据格式（ASCII、波长 nm、对数 dBm 等）；`ClearStatusAsync()` 发送 `*CLS`。
- **自定义传输层 / 单元测试替身**：通过 `CustomCommunicationOption` 注入自实现的 `ICommunication` 或工厂委托即可脱离物理仪器测试完整协议流程：

```csharp
var custom = new CustomCommunicationOption(
    InstrumentConnectionMode.Tcp,
    () => new MyCustomTransport(),
    timeout: 3000);

await using var osa = SpectrometerFactory.Create(SpectrometerModel.Cy6362D, custom);
```

---

## BarChip 测试系统集成说明

在 BarChip 系统中，4 个驱动类保留了 `[HardwareModel(...)]` 特性和 `public Xxx(InstrumentOption)` 构造函数：

1. 在「系统设置 → 硬件配置 → 添加设备」选择「光谱仪」和具体型号，填写该型号支持的通信参数。
2. 在工位绑定后，通过 `lease.GetSpectrometer("osa1")` 获取 `ISpectrometer` 实例（底层连接由 `HardwareRuntimeService` 统一托管与重连，此时 `CanRecreateCommunication` 为 `false`）。
3. 首次光谱操作自动完成握手、`*IDN?` 核对与格式初始化；若在扫描未完成时取消操作，连接会被标为失效并由宿主硬件服务负责重连。

---

## 协议实现与新增型号

各型号驱动直接继承 `SpectrometerBase`：基类负责会话锁、事务超时、取消保护、重连和扫描等待；`Aq6370`、`Cy6362D`、`Ae8600`、`Ms9740` 各自独立生成 SCPI 命令并解析响应。即使命令含义相近，也不要将某个型号的命令序列直接复用到另一型号。`SpectrumProtocol` 仅提供无设备命令的数值格式化、ASCII/IEEE 488.2 块解析、轨迹校验和缺测值过滤。

已核对的关键型号差异（依据 C++ 驱动 `AQ6370 V1.0.10`、`CY6362D V1.0.4`、`AE8600 V1.0.03`、`MS9740 V1.0.9` 与中间层 `V1.0.33`）：
- **AQ6370 系列**：TCP 命令使用 `\r\n` 结束符，支持 `AQ6360 / AQ6370 / B / C / D / E`，原版 `AQ6370` DFB 查询使用 `:CALCulate:DATA?`（5 项），后续版本使用 `:CALCulate:DATA:DFBLD?`（12 项含 `Krms`）；扫描完成查询 `:stat:oper:even?`。
- **CY6362D**：平均次数使用 `:TRACe:ATTRibute:RAVG:TRA`，速度值为 `0` / `1`，启动命令 `:INITIATE`，扫描完成查询 `:STATus:OPERation:CONDition?`；DFB 与 FP 均统一查询 `:CALCulate:DATA?`，且依据 C++ `V1.0.4` 驱动未启用 `:SENSe:SETTing:SMOothing`。
- **AE8600 系列**：支持 `AE8X / AE8500 / AE8600`，读取 A 轨迹功率使用 `:TRACE:DATA:Y? 0`。
- **MS9740 系列**：使用 Anritsu 短命令（`CNT`/`SPN`/`WSS`/`SSI`/`MOD?`/`DCA?`/`DQA?`/`APR?`），初始化设为 `DSP NRM` 与 `LOG 10`，通过 `VideoBandwidthHz` 和 `SmoothingPoints` 控制灵敏度与平滑，由轨迹起止波长和点数还原波长轴。
