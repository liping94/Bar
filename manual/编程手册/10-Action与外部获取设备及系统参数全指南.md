# 10 Action 内与外部获取硬件设备及系统参数全指南

[返回手册目录](../BarChip开发编程手册.md)

本章系统梳理 **`BarChip` 系统中“在 Action 内”与“在 Action 之外（ViewModel、业务服务、独立工具）”获取硬件设备与系统配置参数的全部途径、契约、单位约定、未配置时的处理范式与避坑规则**，帮助开发者在任意场景下准确、安全、无遗漏地接通硬件与配置。

---

## 一、全景架构与 6 大场景速查

```mermaid
flowchart LR
    subgraph AppConfig["配置与运行数据来源"]
        Plan["测试计划 JSON<br/>CommonTestSettings / StationConditions / 料盒"]
        Machine["机台设置 JSON<br/>MachineTestSettingsStore"]
        Storage["数据存储 JSON<br/>DataStorageSettingsStore"]
        DbJson["database.json / log.json<br/>DatabaseOptions / Serilog"]
        HwJson["硬件目录<br/>HardwareService (HardwareInfo)"]
    end

    subgraph InAction["场景 A：在 Action / C# 脚本内"]
        StationAct["工位 Action (OperationRunData)<br/>IStationHardware + IProcessContext"]
        PreflightAct["预检 Action (ProductionPreflightData)<br/>IPreflightDevices"]
        DeferredAct["整 Bar 延迟 Action (BarCompletionContext)<br/>IDeferredBarAction"]
        ScriptAct["C# 脚本 (FlowScriptGlobals)<br/>Context / Hardware / Parameters / Run"]
    end

    subgraph OutAction["场景 B：在 Action 之外"]
        VmSvc["WPF ViewModel / 校准与诊断服务<br/>AppContext + HardwareService + Store"]
        Algo["无 UI 算法库<br/>窄接口 / 快照参数入参"]
        Tool["独立控制台 / 调试工具<br/>SourceMeterFactory 等直连 + LocalStorage"]
    end

    Plan --> StationAct & PreflightAct & VmSvc
    Machine --> StationAct & PreflightAct & VmSvc
    Storage --> DeferredAct & VmSvc
    DbJson --> VmSvc
    HwJson --> StationAct & PreflightAct & VmSvc
```

| 所处位置 / 场景 | 获取硬件设备入口 | 获取系统配置参数入口 | 连接所有权 |
| --- | --- | --- | --- |
| **1. 工位业务 Action**（默认 `FlowActionScope.Station`） | 构造函数注入 `IStationHardware` → `AcquireAsync` / `AcquireSourceChannelAsync` | `context.GetData<OperationRunData>()`、`context.GetCommonSettings<T>()`、`context.GetStationSettings<T>()`、节点 `[FlowParameter]` | 宿主 `HardwareRuntimeService` 共享持有，租约仅独占使用权 |
| **2. 预检总流程 Action**（`FlowActionScope.Preflight`） | 构造函数注入 `IPreflightDevices`（只读状态/温控） | `context.GetData<ProductionPreflightData>().Stations`、`context.GetCommonSettings<T>()` | 由宿主管理（预检只读不借用测量租约） |
| **3. 整 Bar 延迟收尾 Action**（`IDeferredBarAction`） | 通常不操作设备；如需外部资源请注入宿主服务 | `BarCompletionContext.Run`、`context.Get<T>()`、`ProductionResultStore`、宿主注入配置读取器 | — |
| **4. 节点 C# 脚本**（`SupportsScript = true`） | 全局属性 `Hardware` / `AcquireDevicesAsync(...)` | 全局属性 `Context`、`Run`（等价 `OperationRunData`）、`Parameters["属性名"]` | 宿主 `HardwareRuntimeService` 共享持有 |
| **5. WPF ViewModel / 诊断与校准服务** | 注入 `HardwareService` → `DeviceRuntime.AcquireAsync`；或 `TemperatureCalibrationService` / `LineMaterialService` | 注入 `AppContext`（`InitParam`、`Condition`、`CaptureRuntimeCondition`、`MachineTestSettingsStore`、`DataStorage`）及 `AccountInfo` / `PermissionSession` / `LangService` | `HardwareService` 管理全局长连接 |
| **6. 独立控制台 / 无 UI 算法或调试程序** | `SourceMeterFactory` / `DigitalMultimeterFactory` / `SpectrometerFactory` / `VisaResourceDiscovery` | 算法由调用方传入 `StationTestSettings` 等快照；独立工具可用 `LocalStorage` 读取本地 JSON | 调用方独占创建并负责 `DisposeAsync()` |

---

## 二、在 Action 内获取硬件设备

### 2.1 构造函数注入规则（必须遵守）

1. `FlowServiceRegistration` 使用 Prism 容器按**瞬态（Transient）**解析每个流程节点对应的 Action 实例：
   - 允许在公开构造函数中注入在 `App.RegisterTypes`、`MainNavigationModule` 或 `FlowRuntimeModule` 注册的服务，最常用的是 **`IStationHardware`**（工位设备租约服务）或 **`IPreflightDevices`**（预检设备服务）。
   - **禁止定义多个公开构造函数**（推荐使用 C# 主构造函数 `public class MyAction(IStationHardware hardware) : BaseAction`），以免容器解析产生歧义。
   - **Action 不参与连接管理**：绝对不要在 Action 内调用设备的 `Open()`、`Close()`、`Reconnect()`、`Dispose()` 或自己 `new Keithley2602B(...)`。共享物理会话由 `HardwareService` 与 `HardwareRuntimeService` 统一维护。

### 2.2 设备定位方式：按「用途角色」还是按「设备 Key」？

工位上挂接设备有两种映射层次，定位规则如下：

| 设备类型 | 工位中的定位方式 | 适用方法 | 未配置时如何判断（避免直接抛异常） |
| --- | --- | --- | --- |
| **源表通道（LD / EA / 前光 / 背光 / 发散角 / SOA）** | 通过「用途分配」(`StationSourceAssignment`) 绑定到某台源表和物理通道号（`1` 起） | `context.FindSource(StationSourceRole.LdOutput)` 或 `hardware.AcquireSourceChannelAsync(context, role, token)` | `context.TryFindSource(role)` 返回 `(string Key, int Channel)?` |
| **源表整机** | 按工位绑定 Key（例如 `"smu1"`、`"smu2"`） | `hardware.AcquireSourceMeterAsync(context, key, token)` | `context.TryFindDevice(StationDeviceKinds.SourceMeter, key)` |
| **光谱仪** | 按工位绑定 Key（例如 `"osa1"`），单台时可省略 Key | `hardware.AcquireSpectrometerAsync(context, key, token)` | `context.TryFindDevice(StationDeviceKinds.Spectrometer)` |
| **数字万用表** | 按工位绑定 Key（DMM7512 双模块各自一个 Key） | `hardware.AcquireDevicesAsync(...)` → `lease.GetDigitalMultimeter(key)` | `context.TryFindDevice(StationDeviceKinds.DigitalMultimeter)` |
| **运动控制器** | 按工位绑定 Key（例如 `"motion1"`） | `hardware.AcquireMotionControllerAsync(context, key, token)` | `context.TryFindDevice(StationDeviceKinds.MotionController, key)` |
| **光开关 / 电开关** | 按工位绑定 Key（可带 `OpticalPort` / `ElectricalRoute`） | `AcquireOpticalSwitchAsync` / `AcquireElectricalSwitchAsync` | `context.TryFindDevice(StationDeviceKinds.OpticalSwitch)` |

### 2.3 六大类工位设备的完整获取与调用示范

#### A. 源表单用途通道：快速安全加电与关断

```csharp
using BarChip.Flow.Extensions;
using BarChip.Flow.Measurements;
using BarChip.Hardware.Abstractions;
using FlowEngine;
using Instrument.Models;

public sealed class MeasureVfExampleAction(IStationHardware hardware) : BaseAction
{
    public override string Name => "测 Vf 示例";

    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        await context.WaitIfPausedAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        // 若工位未配置 LdOutput，先判断并给出清晰提示（也可用 FindSource 直接抛配置异常）
        if (context.TryFindSource(StationSourceRole.LdOutput) is not var (key, channelNo))
        {
            context.Log("当前工位未配置 LdOutput 源表用途（示例推荐绑定 Key=smu1, Channel=1）。", FlowLogLevel.Warning);
            return;
        }

        // 方式 1：按用途直接取得单个通道租约（内部仍持有整台源表的独占租约）
        using var lease = await hardware.AcquireSourceChannelAsync(context, StationSourceRole.LdOutput, cancellationToken);
        var channel = lease.Device;

        // 单位换算：测试条件通常为 mA，驱动统一使用 SI 单位 A / V
        var reading = SourceMeterMeasurements.Measure(
            channel,
            level: 0.050, // 50 mA
            new SmuSourceSettings(SourceMode.Current, ComplianceLimit: 5.0) { SenseMode = SmuSenseMode.FourWire },
            new SmuMeasurementSettings { Nplc = 1.0, Delay = TimeSpan.FromMilliseconds(2) },
            cancellationToken);

        context.Log($"通道 {key}#{channelNo}({channel.Name}) 实测 Vf = {reading.VoltageVolts:F4} V");
    }
}
```

#### B. 源表多用途合并去重 + 冻结档位校验（`SourceRangeRequest`）

当同一台双通道源表（如 Keithley 2602B，`Key = "smu1"`）的通道 1 用于 `LdOutput`、通道 2 用于 `EaOutput` 时，**绝对不能对 `"smu1"` 发起两次请求，也绝对不能申请一个租约后再嵌套申请第二个租约**，而必须按 Key 合并为一条 `StationDeviceRequest` 并携带 `SourceRangeRequest`：

```csharp
// 1. 解析多路用途（未配置时可使用示例占位说明）
var ld = context.TryFindSource(StationSourceRole.LdOutput) ?? ("smu1", 1);
var ea = context.TryFindSource(StationSourceRole.EaOutput);

// 2. 使用 StationExtension.TryToRangeRequest 把冻结的 InstrumentRange 转为租约校验请求
var rangesForKey = new Dictionary<string, List<SourceRangeRequest>>(StringComparer.Ordinal);
void AppendRange(string deviceKey, SourceRangeRequest? req)
{
    if (req is null) return;
    if (!rangesForKey.TryGetValue(deviceKey, out var list)) rangesForKey[deviceKey] = list = [];
    if (list.All(x => x.Role != req.Role)) list.Add(req); // 同一设备同一角色只能提交一条量程请求
}

AppendRange(ld.Key, livCondition.CurrentRange.TryToRangeRequest(SourceRangeRole.Current));
AppendRange(ld.Key, livCondition.VoltageRange.TryToRangeRequest(SourceRangeRole.Voltage));

var requests = new[] { ld.Key, ea?.Key }
    .OfType<string>()
    .Distinct(StringComparer.Ordinal)
    .Select(k => new StationDeviceRequest(StationDeviceKinds.SourceMeter, k)
    {
        Ranges = rangesForKey.TryGetValue(k, out var r) ? r.ToArray() : []
    })
    .ToArray();

using var lease = await hardware.AcquireAsync(context, requests, cancellationToken);
var ldSweep = lease.GetSourceChannel<ISmuSweepChannel>(context, StationSourceRole.LdOutput);
// 注意：StationHardwareService 会校验所有 Ranges 对应的档位均已在硬件页标记 Verified=true
```

#### C. 光谱仪 + 源表 + 光开关原子协同采集

```csharp
var (ldKey, ldCh) = context.TryFindSource(StationSourceRole.LdOutput) ?? ("smu1", 1);
var osaKey = context.TryFindDevice(StationDeviceKinds.Spectrometer)?.Key ?? "osa1";
var oswBinding = context.TryFindDevice(StationDeviceKinds.OpticalSwitch);

var requests = new List<StationDeviceRequest>
{
    new(StationDeviceKinds.SourceMeter, ldKey),
    new(StationDeviceKinds.Spectrometer, osaKey)
};
if (oswBinding is not null) requests.Add(new(StationDeviceKinds.OpticalSwitch, oswBinding.Key));

using var devices = await hardware.AcquireAsync(context, requests, cancellationToken);
var ldChannel = devices.GetSourceMeter(ldKey).Channel(ldCh) as IDcSourceChannel
    ?? throw new NotSupportedException("通道不支持直流输出。");
var osa = devices.GetSpectrometer(osaKey);

// 如绑有光开关，先切换光路端口
if (oswBinding?.OpticalPort is { } port)
    await devices.GetOpticalSwitch(oswBinding.Key).SelectPortAsync(port, cancellationToken);

// 保持 LD 直流偏置期间完成光谱扫频；结束或异常时自动确认关断 LD
var measurement = await SourceMeterMeasurements.WithDcOutputAsync(
    ldChannel,
    level: 0.080,
    new SmuSourceSettings(SourceMode.Current, 5.0),
    async ct =>
    {
        await osa.InitializeAsync(new CommandOptions { CancellationToken = ct });
        return await osa.SweepAsync(new SpectrumSweepSettings
        {
            CenterWavelengthNm = 1310,
            SpanNm = 20,
            ResolutionNm = 0.05
        }, new CommandOptions { CancellationToken = ct });
    },
    cancellationToken);
```

#### D. 源表 + 数字万用表（DMM6500 / DMM7512）硬件同步采集

```csharp
var (smuKey, _) = context.TryFindSource(StationSourceRole.LdOutput) ?? ("smu1", 1);
var dmmKey = context.TryFindDevice(StationDeviceKinds.DigitalMultimeter)?.Key ?? "dmm1";

using var lease = await hardware.AcquireAsync(context,
[
    new StationDeviceRequest(StationDeviceKinds.SourceMeter, smuKey),
    new StationDeviceRequest(StationDeviceKinds.DigitalMultimeter, dmmKey)
], cancellationToken);

var sweepChannel = lease.GetSourceChannel<ISmuSweepChannel>(context, StationSourceRole.LdOutput);
var digitizer = lease.GetDigitalMultimeter(dmmKey) as ITriggeredDigitizer
    ?? throw new InvalidOperationException($"万用表 {dmmKey} 不支持外部触发数字化采集。");

// 源表每个点发出低电平脉冲，DMM6500/DMM7512 接到脉冲边沿后同步采电压/电流
var syncResult = SynchronizedSmuMeasurements.RunSweep(
    sweepChannel, sweepSettings, digitizer, dmmSettings,
    new CommandOptions { Timeout = TimeSpan.FromSeconds(30), CancellationToken = cancellationToken });
```

> 若使用 **DMM7512 双模块机箱**，两个 IP 模块可在工位中分别绑定为 `"dmm_v"` 和 `"dmm_i"`，在同一次 `AcquireAsync` 申请 `smuKey` + `"dmm_v"` + `"dmm_i"`，然后调用 `SynchronizedSmuMeasurements.RunSweep(sweepChannel, sweepSettings, (modV, vCfg), (modI, iCfg), options)`。

#### E. 运动控制器与电开关

```csharp
// 运动控制器（Key 默认 "motion1"）
using var motionLease = await hardware.AcquireMotionControllerAsync(context, "motion1", cancellationToken);
ITcpCommunicationClient motion = motionLease.Device;
// var resp = await motion.SendAndWaitAsync<MyReq, MyResp>(req, TimeSpan.FromSeconds(5), cancellationToken);

// 电开关（支持使用工位绑定配置的 ElectricalRoute）
var esw = context.TryFindDevice(StationDeviceKinds.ElectricalSwitch)
    ?? throw new InvalidOperationException("请绑定电开关。");
using var eswLease = await hardware.AcquireElectricalSwitchAsync(context, esw.Key, cancellationToken);
await eswLease.Device.SelectRouteAsync(esw.ElectricalRoute ?? "CH1", cancellationToken);
```

#### F. 当设备尚未在工位配置时如何处理？

- **生产级 Action**（`FlowActionAvailability.Production`）：应直接通过 `context.FindSource(...)` 或 `hardware.AcquireAsync(...)` 抛出明确的中文配置缺失异常，防止未接设备误跑出假数据。
- **演示 / 模板 / 联调阶段 Action**（`FlowActionAvailability.Demonstration`）：可像 `BarChip.Flow/Actions/` 中 10 个示例 Action 那样，先用 `context.TryFindSource(...)` / `context.TryFindDevice(...)` 探测绑定状态；**若未配置则打印包含推荐 `Role` 与示例 `Key`（如 `smu1` / `osa1` / `dmm1` / `motion1`）的日志并走模拟或跳过实机调用**，同时把完整的实机租赁写法保留在私有示例方法中，现场接好设备即可零改动切换。

### 2.4 租约并发与防死锁黄金法则

1. **一次申齐，禁止嵌套**：一个 `ExecuteAsync` 中如果同时要源表、光谱仪、光开关、万用表，**必须合并到一次 `hardware.AcquireAsync(context, requests, token)`**。持有 `lease1` 时再调 `AcquireAsync` 会直接被 `HardwareRuntimeService` 拦截报错（`"同一 Action 上下文不能嵌套或并发申请设备"`）。
2. **用完即放，必须 `using`**：始终使用 `using var lease = ...`，确保设备操作完或抛异常时立刻归还租约给其他并发工位或测试任务。
3. **响应暂停与取消**：在申请设备前调用 `await context.WaitIfPausedAsync(cancellationToken);`，在循环中检查 `cancellationToken.ThrowIfCancellationRequested();` 与 `context.IsEndRequested`。
4. **物理安全关断**：只要手动调用了 `EnableOutput` 或 `EnablePulseOutput`，必须放在 `try / finally` 中调用 `DisableOutput()` 并核对关断；优先复用 `SourceMeterMeasurements.Measure` / `WithDcOutputAsync` 或 `RunSweep`。

---

## 三、在 Action 内获取系统配置参数

`BarChip` 在测试启动或编辑器试运行时会自动捕获一份**深拷贝运行快照**（`ConfigurationSnapshot.Capture`），所有 Action 按**只读**约定从上下文读取这些参数。

### 3.1 六层参数读取总览

| 参数层级 | 读取代码（Action 内） | 说明与注意事项 |
| --- | --- | --- |
| **1. 节点自身配置参数** | Action 属性直接读 `this.Index` 等<br>（脚本：`Parameters["Index"]`） | 由 `[FlowParameter]` 声明，执行前由引擎转换并赋值；不要在属性 setter 中操作设备 |
| **2. 本次运行数据与物料身份** | `var run = context.GetData<OperationRunData>();` | `TestRunId`、`StationId`、`StationName`、`BarId`、`BarName`、`SlotNumber`、`ChipNumber`、`ChipCount`、`Operator`、`Product`、`Batch`、`Wafer`、`ScanNumber`、`CurrentPoint`、`PointPlan`、`Result` |
| **3. 工位测试条件（全部 9 大条件）** | `var settings = run.Settings;`（类型为 `StationTestSettings`） | 见下表 3.2 详细字段清单 |
| **4. 计划公共参数与料盒颗数** | `var plan = context.GetCommonSettings<ITestPlanSettings>();` | `plan.CommonTestSettings`（芯片尺寸、定位像素、NG 打点、合格电压窗、LIV 前恒流检查）与 `plan.ChipsPerBar`（料盒规格每 Bar 颗数） |
| **5. 系统机台测试设置** | `var machine = context.GetCommonSettings<IMachineTestConfiguration>().MachineTestSettings;` | 结束模式、连续失败/NG 告警阈值、条码识别模式及长度、视觉存在性开关、**市电频率 `LineFrequencyHz`** |
| **6. 工位绑定与温控快照** | `var station = context.GetStationSettings<IStationRuntimeSettings>();` | `StationId`、`StationName`、`DeviceBindings`、`SourceAssignments`、`TemperatureCondition`（预检与工位通用） |

> 提示：若 Action 可能在没有完整宿主（例如单元测试）下运行，可使用新增扩展 `context.TryGetCommonSettings<T>()` 与 `context.TryGetStationSettings<T>()` 安全读取，避免在非必要路径直接抛异常。

### 3.2 `StationTestSettings` 全部测试条件及单位对照

| 条件入口 | 模型类型 | 关键字段 | 单位 |
| --- | --- | --- | --- |
| `settings.GetLivCondition(index)` | `LivCondition` | `StartCurrent` / `EndCurrent` / `StepCurrent`、`TimingMode`、`PulseWidth` / `PulsePeriod` / `ContinuousPeriod`、`IoSamplingDelay` / `VfSamplingDelay` / `PoSamplingDelay` / `ImSamplingDelay`、`IntegrationTime`、`MpdReverseVoltage`、`EaBias`、`SoaBias`、`CurrentRange` / `VoltageRange` / `PowerRange` / `BacklightRange`、`Metering`（`Find(DataType.Ith)` / `Find(DataType.Vf)`） | 电流 **mA**、电压 **V**、时间 **μs** |
| `settings.GetEaCondition(index)` | `EaCondition` | `ScanEnabled`、`StartVoltage` / `StepVoltage` / `EndVoltage`、`ScanMode`、`ContinuousPeriod` / `PulseWidth` / `PulsePeriod`、`SamplingDelay` / `IntegrationTime`、`LdCurrent`、`SoaBias`、`CurrentRangeSelection`、`Points` | 电压 **V**、电流 **mA**、时间 **μs** |
| `settings.GetSoaCondition(index)` | `SoaCondition` | `Enabled`、`StartCurrent` / `EndCurrent` / `StepCurrent`、`TimingMode`、`ContinuousPeriod` / `PulseWidth` / `PulsePeriod`、`LdCurrent`、`EaBias`、`CurrentRange`、`Linearity` / `Kink` / `Resistance`、`Points` | 电流 **mA**、时间 **μs** |
| `settings.IrVrCondition` | `IrVrCondition` | `IrScan`（`Start` / `Step` / `End` 为 **V**）、`VrScan`（`Start` / `Step` / `End` 为 **μA**）、`Interval` / `Sampling` / `Integration`（**μs**）、`CurrentRange` / `VoltageRange`、`Points`（`IrVrPointCondition`） | Ir: **V**；Vr: **μA**；时间: **μs** |
| `settings.SpectralCondition` | `SpectralCondition` | `TestMode`、`AnalysisMode`、`CenterWavelength`、`UseSpan`/`Span`、`UseSpectralWidthAttenuation`/`SpectralWidthAttenuation`、`UseMask`/`Mask`、`TimingMode`、`PulseWidth`/`PulsePeriod`/`ContinuousPeriod`/`SamplingDelay`/`IntegrationTime`、`ConditionItems`、`WavelengthDifferenceRules` | 波长 **nm**、衰减/掩蔽 **dB**/**nm**、时间 **μs** |
| 逐点光谱点条件（`run.CurrentPoint.Configuration<SpectralPointCondition>()`） | `SpectralPointCondition` | `IthEnable`、`UsesIth`、`AddFunItem`（加电方式与 `Value`）、`UseCenterWavelength`/`CenterWavelength`、`UseSpan`/`Span`、`UseResolution`/`Resolution`、`UseSensitivity`/`Sensitivity`/`VideoBandwidthHz`、`EaBiasMode`/`EaVoltage`/`EaCurrent` | 波长 **nm**、带宽 **Hz** |
| `settings.DivergenceCondition` | `DivergenceCondition` | `Enabled`、`StartAngle` / `EndAngle`、`PeakPowerRatio`、`MovingAveragePoints`、`TimingMode`、`UseIthOffset`、`LdCurrent`、`EaBiased`/`EaVoltage`、`SoaEnabled`/`SoaCurrent`、`PowerRange` | 角度 **°**、比例 **%**、电流 **mA**、时间 **μs** |
| `settings.TemperatureCondition` | `TemperatureCondition` | `Mode`（`Controlled` / `Uncontrolled`）、`TargetTemperature`、`LowerTolerance`、`UpperTolerance` | **°C** |
| `settings.TemperatureCalibration` | `TemperatureCalibrationCondition` | `WorkingTemperature`、`Offset`、`ControllerSetpoint`（只读计算属性） | **°C** |
| `settings.Calibration` | `CalibrationCondition` | `FrontCoefficient`、`BackCoefficient`、`VoltageCoefficient`、`ThresholdOffset`、`ResistanceOffset`、以及耦合/模式/标准值记录 | 系数无量纲，偏移按对应物理量 |

**单位换算速查（工位参数 → Instrument / Spectrometer 驱动）：**
- 毫安 mA → 安培 A：`ma / 1000.0`
- 微安 μA → 安培 A：`ua / 1e6`
- 微秒 μs → `TimeSpan`：`StationExtension.FromMicroseconds(us)`（.NET 6 下按 `1 μs = 10 ticks` 换算）
- 积分时间（μs）与市电频率（Hz） → `NPLC`：`Math.Clamp(integrationUs / 1e6 * machine.LineFrequencyHz, 0.001, 25)`

### 3.3 C# 节点脚本（`SupportsScript = true`）中的读取写法

脚本运行在 `FlowScriptGlobals` 环境中，预置了 `Context`、`Parameters`、`CancellationToken`、`Hardware`、`Run`（等价 `Context.GetData<OperationRunData>()`）与 `AcquireDevicesAsync(...)`：

```csharp
await Context.WaitIfPausedAsync(CancellationToken);

// 1. 节点参数（自动按 [FlowParameter] 类型转换）
int index = (int)Parameters["Index"]!;

// 2. 运行数据、工位条件、公共与机台设置
var liv = Run.Settings.GetLivCondition(index);
var common = Context.GetCommonSettings<ITestPlanSettings>().CommonTestSettings;
var machine = Context.GetCommonSettings<IMachineTestConfiguration>().MachineTestSettings;

// 3. 申请设备（支持直接写 Key，脚本扫描器 StationDeviceUsage 会自动识别字面量 Key）
using var devices = await AcquireDevicesAsync(
    new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1"));
var smu = devices.GetSourceMeter("smu1");
Context.Log($"脚本读取到 {smu.Identity}，ChipWidth={common.ChipWidth} μm，市电={machine.LineFrequencyHz} Hz。");
```

### 3.4 非工位普通执行期的 3 种特殊 Action 上下文

1. **预检总流程 Action**（`Scope = FlowActionScope.Preflight`）：
   - `context.GetData<ProductionPreflightData>()` 取得 `Stations`（`IReadOnlyList<IStationRuntimeSettings>`）；
   - 通过构造函数注入 `IPreflightDevices` 检查 `devices.IsConnected(deviceId)` 或 `devices.ReadTemperatureAsync(stationId, token)`；
   - 不满足放行条件时调用 `data.Reject(context, "拒绝原因")`（自动打警告日志并切换出口至 `FlowOutput.ConditionNotMet`）。
2. **共享边界 Action**（`Scope = FlowActionScope.Shared`，如 `StartAction`、`EndAction`）：
   - 可能同时被「工位流程」和「预检总流程」执行，建议用 `context.GetData<object>()` 模式匹配区分：
     ```csharp
     if (context.GetData<object>() is OperationRunData run) { /* 工位开始/结束 */ }
     else if (context.GetData<object>() is ProductionPreflightData preflight) { /* 预检开始/结束 */ }
     ```
   - `EndAction` 内还可检查 `context.LastError` 判断是否走异常分支进入结束。
3. **整 Bar 延迟收尾 Action**（`DeferredAfterBar = true`，实现 `IDeferredBarAction`）：
   - 如 `CsvExportAction`、`SourceDataExportAction` 场景中涉及读取系统目录 `DataStorageSettings` 或数据库 `ProductionResultStore`：它们不在 `IProcessContext` 内，而是**通过 Prism DI 注入宿主单例服务**（例如 `App.RegisterTypes` 将 `AppContext.DataStorage.ReadAsync` 注入到 `ICsvReportExporter`），然后在 `ExecuteAfterBarAsync(BarCompletionContext context, ...)` 中消费。

---

## 四、在 Action 之外（非 Action 场景）获取硬件设备与系统参数

### 4.1 场景 A：在 WPF ViewModel / 校准与诊断服务中获取硬件设备

所有长连接生命周期由 **`HardwareService`**（设备目录与连接管理）和 **`HardwareRuntimeService`**（`hardwareService.DeviceRuntime`，线程安全独占锁与驱动实例缓存）托管。在 `BarChip.View` 或注册到 Prism 容器的服务中，通过构造函数注入 `HardwareService`：

1. **查询在线与占用状态**：
   ```csharp
   var runtime = hardwareService.GetRuntime(deviceId); // 返回 HardwareRuntime (Status, IsInUse, Message)
   bool connected = hardwareService.DeviceRuntime.GetConnectionState(deviceId) == HardwareConnectionState.Connected;
   ```
2. **发现本机串口或 VISA 设备资源**：
   ```csharp
   IReadOnlyList<string> comPorts = HardwareService.GetSerialPorts();
   bool visaOk = HardwareService.TryGetUsbVisaResources(out var usbResources, out var visaError);
   ```
3. **按设备 GUID 临时租用并执行测量（与生产共用同一互斥队列）**：
   ```csharp
   // 1) 在 UI 线程安全读取 HardwareInfo 并转为不可变描述 HardwareDevice
   var device = await hardwareService.OnUiAsync(async () =>
   {
       await hardwareService.InitializeAsync();
       cancellationToken.ThrowIfCancellationRequested();
       var info = hardwareService.Devices.SingleOrDefault(d => d.Id == deviceId)
           ?? throw new InvalidOperationException("找不到指定硬件设备。");
       return HardwareService.Describe(info);
   });

   // 2) 使用独立 owner 对象向 DeviceRuntime 申请独占租约
   var owner = new object();
   var request = new Dictionary<string, HardwareDevice> { ["diag-smu"] = device };
   using var lease = await hardwareService.DeviceRuntime.AcquireAsync(owner, request, cancellationToken);

   var smu = lease.GetSourceMeter("diag-smu");
   var reading = SourceMeterMeasurements.Measure(
       smu.Channel(1),
       level: 0.010,
       new SmuSourceSettings(SourceMode.Current, 5.0),
       cancellationToken: cancellationToken);
   ```
   > 若需要像工位流程一样把「多台已连接设备」组合使用，只需在 `request` 字典中同时放入多个 `(key, HardwareDevice)` 一次性调用 `AcquireAsync`。

### 4.2 场景 B：温控器与整线上下料控制器的接入与读取

这两类硬件属于宿主扩展接口，由硬件驱动宿主在启动或绑定阶段登记到独立单例服务：

- **工位温控器**（`TemperatureCalibrationService`）：
  - 注册绑定：`temperatureService.Bind(stationId, myTempController);`
  - 外部读取/控温：`var ctrl = temperatureService.GetController(stationId);` → `await ctrl.ReadAsync(ct)` / `await ctrl.SetSetpointAsync(temp, ct)` / `await ctrl.SetOutputAsync(true, ct)`。
  - 参见 [CalibrationViewModel.cs](../../BarChip.View/ViewModels/CalibrationViewModel.cs) 与 [TemperatureCalibrationService.cs](../../BarChip.View/Services/Devices/TemperatureCalibrationService.cs)。
- **整线物料搬运**（`LineMaterialService`）：
  - 注册绑定：`lineMaterialService.Bind(myMaterialController);`
  - 读取调用：`var controller = lineMaterialService.Controller;` → `LoadAsync` / `TransferAsync` / `UnloadAsync`。

### 4.3 场景 C：在 WPF ViewModel / 业务服务中获取所有系统参数

在 `BarChip.View` 中通过构造函数注入 **`AppContext`**（`BarChip.View.Store.AppContext`，单例如 `AppContext.Instance` 已注册为 Prism 单例），即可访问全部配置与独立 Store：

| 要读取的系统内容 | Action 外读取方式（注入 `AppContext` 及相关服务） | 所属类 / 位置 |
| --- | --- | --- |
| **等待参数初始化完成** | `await appContext.InitParam;` | `BarChip.View.Store.AppContext` |
| **当前编辑态测试计划 & 公共参数** | `var plan = appContext.Condition!;`<br>`var common = plan.CommonTestSettings;`<br>`var chipsPerBar = plan.OperationCondition.SelectedMagazine.ChipsPerBar;` | `ProcessCondition` |
| **冻结的运行态参数快照（含已启用工位 & 保存颗数）** | `var snapshot = appContext.CaptureRuntimeCondition(useSavedChipCount: true);` | `AppContext.CaptureRuntimeCondition` |
| **指定工位的测试条件与设备绑定** | `var station = appContext.Condition!.StationConditions.Single(s => s.Id == stationId);`<br>（在工位配置子页直接继承 `StationPageViewModel`，使用 `Station` 属性） | `StationCondition`、`StationPageViewModel` |
| **系统机台设置** | `var machine = await appContext.MachineTestSettingsStore.ReadAsync(ct);` | `MachineTestSettingsStore` |
| **系统数据存储目录** | `var storage = await appContext.DataStorage.ReadAsync(ct);` | `DataStorageSettingsStore` |
| **工位曲线配置与 CSV 模板** | `appContext.GetPlotTypes(stationId)` / `appContext.CsvTemplates` | `PlotTypeConfigurationService` / `CsvTemplateStore` |
| **历史生产轮次与 Chip 结果** | 注入 `ProductionResultStore`：`await resultStore.FindRunsAsync(...)` / `ResultsAsync(runId, ct)` | `BarChip.Flow.Operation.ProductionResultStore` |
| **数据库连接配置与会话工厂** | 注入 `DatabaseOptions` / `IDatabaseServiceFactory` | `BarChip.Data.Abstractions` |
| **当前登录用户 / 权限 / 语言 / 主题 / 通知** | `AccountInfo.Instance.User`、`PermissionSession.Current.CanAccess(code)`、`LangService.Instance`、`ThemeService`、`INotificationService` | `BarChip.Common` / `BarChip.PermissionControl` / `BarChip.Language` |
| **脱离执行上下文解析流程节点参数** | 用 `ActionCatalog.Find(node.GetActionId())` 找到 `FlowParameterDescriptor`，调用 `descriptor.TryConvert(text, out value, out error)` | `BarChip.Flow.Metadata.ActionCatalog` |

### 4.4 场景 D：无 UI 纯后台算法 / 业务类库如何获取参数

`BarChip.Common`、`BarChip.Flow`、`Instrument` 等底层库**不引用 `BarChip.View` 和 WPF**。要在无 UI 服务中复用：
1. 由调用方（UI 或宿主服务）先在边界准备好 `StationTestSettings`、`CommonTestSettings`、`MachineTestSettings` 或 `PointPlan`，再以方法参数传给算法。
2. 需要异步读取宿主设置（如存储目录、MES 密钥）时，在 `BarChip.Flow`（或 `BarChip.Common`）定义窄接口（如 `ICsvTemplateProvider`、`Func<CancellationToken, Task<DataStorageSettings>>`），在 `BarChip.App/App.xaml.cs` 的 `RegisterTypes` 中绑定到 `AppContext`。

### 4.5 场景 E：独立控制台 / 外部调试工具直接控制设备与读取本地配置

如果你正在编写脱离 `BarChip.App` 独立运行的控制台程序、自动化测试脚本或产线标定小工具：

1. **直接创建独占连接的设备驱动（需自行 `OpenAsync` 与 `DisposeAsync`）**：
   ```csharp
   using BarChip.Hardware.Core.Interfaces;
   using BarChip.Hardware.Visa;
   using Instrument;
   using Instrument.Interfaces;
   using Instrument.Models;
   using Spectrometer;

   // 1) TCP 直连 Keithley 2602B（自动启用 5030 DST 端口）
   await using var smu = SourceMeterFactory.CreateTcp(SourceMeterModel.Keithley2602B, "192.168.1.10", 5025);
   await smu.OpenAsync();
   await smu.InitializeAsync();
   var vf = await smu.Channel(1).MeasureVoltageAtCurrentAsync(0.050, 5.0, SmuSenseMode.FourWire);

   // 2) 通过 VISA USB-TMC 扫描并连接 Keithley 源表或 DMM6500
   if (VisaResourceDiscovery.TryFindResources(out var usbDevices, out _, "USB?*::INSTR") && usbDevices.Count > 0)
   {
       await using var usbSmu = await SourceMeterFactory.ConnectAndDetectAsync(VisaOption.FromResource(usbDevices[0]));
       Console.WriteLine($"已自动识别：{usbSmu.Identity}");
   }

   // 3) 独立连接光谱仪
   await using var osa = SpectrometerFactory.CreateTcp(SpectrometerModel.Aq6370, "192.168.1.50", 10001);
   await osa.OpenAsync();
   await osa.InitializeAsync();
   ```
2. **在独立程序中读取本地落盘的系统 JSON 配置**：
   BarChip 的本地配置持久化在 `%LocalAppData%\Pss\Storage\`（由 `FileOperation.LocalStorage.Instance` 管理）：
   ```csharp
   using BarChip.Common.Models;
   using FileOperation;

   var machine = await LocalStorage.Instance.GetAsync<MachineTestSettings>("MachineTestSettings.json") ?? new();
   var storage = await LocalStorage.Instance.GetAsync<DataStorageSettings>("DataStorageSettings.json") ?? new();
   ```

---

## 五、内置 10 个示例 Action 源码对照索引

目前 `BarChip.Flow/Actions/` 下所有预留业务 Action 均已内置“系统参数读取 + 工位设备绑定检查（含未配置举例）+ 可编译实机调用示例”：

| Action 类 | 稳定 ID | 涉及硬件设备 | 读取的系统/工位参数 | 源码位置 |
| --- | --- | --- | --- | --- |
| `LivScanAction` | `builtin.liv` | `LdOutput`、`Front/BackMeasurement`、`Ea/SoaOutput`、可选 DMM | `LivCondition`、`CommonTestSettings`（LIV 前恒流检查）、`MachineTestSettings`（`LineFrequencyHz`）、`Calibration` | [LivScanAction.cs](../../BarChip.Flow/Actions/LivScanAction.cs) |
| `IrVrAction` | `builtin.irvr` | `LdOutput`（或示例 `"smu1"`） | `IrVrCondition`、`CommonTestSettings`（电压上下限）、`MachineTestSettings` | [IrVrAction.cs](../../BarChip.Flow/Actions/IrVrAction.cs) |
| `OsaScanAction` | `builtin.osa` | `LdOutput`、`Spectrometer`（`"osa1"`）、可选 `OpticalSwitch`（`"osw1"`） | `SpectralCondition`、`SpectralPointCondition`、上游 `LivResults.Ith` | [OsaScanAction.cs](../../BarChip.Flow/Actions/OsaScanAction.cs) |
| `EaScanAction` | `builtin.ea` | `EaOutput`、`LdOutput`、`SoaOutput`、`FrontMeasurement` / DMM | `EaCondition`、`Calibration`、`MachineTestSettings` | [EaScanAction.cs](../../BarChip.Flow/Actions/EaScanAction.cs) |
| `SoaScanAction` | `soa.built-in` | `SoaOutput`、`LdOutput`、`EaOutput`、`FrontMeasurement` | `SoaCondition`、`MachineTestSettings` | [SoaScanAction.cs](../../BarChip.Flow/Actions/SoaScanAction.cs) |
| `DivergenceAngleAction` | `divergence-angle` | `LdOutput`、`DivergenceMeasurement`、`MotionController`（`"motion1"`） | `DivergenceCondition`、上游 `LivResults.Ith` | [DivergenceAngleAction.cs](../../BarChip.Flow/Actions/DivergenceAngleAction.cs) |
| `CalculateAction` | `calc-action` | 无硬件（纯计算） | `CommonTestSettings`、`Calibration`、`PointPlan`（`VfPoint` 线性补偿）、上游 `LivResults`/`OsaPoints` | [CalculateAction.cs](../../BarChip.Flow/Actions/CalculateAction.cs) |
| `MonitorAction` | `builtin.monitor` | `MotionController`（`"motion1"`） | `CommonTestSettings`（Chip 尺寸、首颗偏移、NG 打点）、`MachineTestSettings`（视觉开关）、`OperationRunData` | [MonitorAction.cs](../../BarChip.Flow/Actions/MonitorAction.cs) |
| `SourceDataExportAction` | `builtin.csv-sourceData` | 无硬件（文件/图片导出） | `OperationRunData`、`ITestPlanSettings`、`IMachineTestConfiguration`、`ChartImageTargets` | [SourceDataExportAction.cs](../../BarChip.Flow/Actions/SourceDataExportAction.cs) |
| `UploadMesAction` | `builtin.upload.mes` | 无硬件（MES 报文组装） | `OperationRunData`、`ResultItem`（`Passed`/`Rank`/`NgCode`）、`MachineTestSettings`（条码规则） | [UploadMesAction.cs](../../BarChip.Flow/Actions/UploadMesAction.cs) |

> **如何切换到实机生产**：将对应 Action 中的私有示例方法（如 `RunWithRealHardwareExampleAsync`）接入 `ExecuteAsync` 替换模拟分支，经过真实机台与负载验收后，将 `[FlowAction(..., Availability = FlowActionAvailability.Production)]` 调整为正式生产状态即可参与正式生产预检放行。
