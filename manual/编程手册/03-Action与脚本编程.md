# 03 Action 与脚本编程

[返回手册目录](../BarChip开发编程手册.md)

运行边界和 Action 外的读取示例见 [启动与参数](06-启动顺序与参数读取.md)。逐设备的方法、接口和混合设备示例见 [设备接口手册](07-设备接口与调用手册.md)。需要开发新曲线时参阅 [图表数据接入](08-图表数据接入与渲染.md)。

## 从流程画布到执行

`FlowConfiguration` 保存节点、连线、视口和缩放。每个节点的 `Id` 标识一个实例，`ActionId` 对应动作类型，`Mode` 选择 C# 类或 C# 脚本，`Parameters` 保存以属性名为键的编辑文本。连线使用 `SourceId`、`SourceOutput`、`TargetId`。

`ActionCatalog` 从指定程序集收集具体的 `IFlowAction` 及其 `FlowActionAttribute`、`FlowParameterAttribute`。Prism 把发现的 Action 注册为瞬态。构建时克隆整张图，校验节点、出口、可达性、环、参数与脚本，创建启用的原生节点实例并赋值。运行中根据节点结果选择连线，节点位置只供画布使用。同类型的两个节点各自持有配置。一个节点实例可能被同一工位的多颗 Chip、多轮和多个点重复调用，逐颗变量应放在当次方法局部或 `OperationRunData.Result`。

源码见 [FlowConfiguration](../../BarChip.Flow/Configuration/FlowConfiguration.cs)、[FlowValidator](../../BarChip.Flow/Configuration/FlowValidator.cs)、[ActionCatalog](../../BarChip.Flow/Metadata/ActionCatalog.cs)、[FlowServiceRegistration](../../BarChip.View/Profiles/FlowServiceRegistration.cs)、[FlowDefinitionBuilder](../../BarChip.Flow/Runtime/FlowDefinitionBuilder.cs)、[FlowExecutionPlan](../../BarChip.Flow/Runtime/FlowExecutionPlan.cs)。

## 第一个 Action

将完整类加入 `BarChip.Flow/Actions/InspectChipAction.cs`。它读取三个层级的配置，无需设备即可在工位流程执行。

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using BarChip.Common.Models;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("example.inspect-chip", "查看样片上下文",
    Display = "输出工位、样片及计划参数。", SupportsScript = true)]
public sealed class InspectChipAction : BaseAction
{
    public override string Name => "查看样片上下文";

    [FlowParameter("日志标签", Required = true, DefaultValue = "样片", Order = 1)]
    public string Label { get; set; } = "样片";

    [FlowParameter("等待毫秒", DefaultValue = 0, Minimum = 0, Maximum = 5000, Order = 2)]
    public int DelayMs { get; set; }

    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        await context.WaitIfPausedAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var run = context.GetData<OperationRunData>();
        var plan = context.GetCommonSettings<ITestPlanSettings>();
        var machine = context.GetCommonSettings<IMachineTestConfiguration>().MachineTestSettings;
        context.Log($"{Label} {run.BarName}/{run.ChipNumber}，工位 {run.StationName}，"
            + $"计划每 Bar {plan.ChipsPerBar} 颗，本次 {run.ChipCount} 颗，市电 {machine.LineFrequencyHz} Hz。");
        if (DelayMs > 0)
            await Task.Delay(DelayMs, cancellationToken);
    }
}
```

1. 重新构建并启动应用，在「工位配置」打开工位流程动作库，加入两个「查看样片上下文」，将它们串到开始和结束之间。
2. 给第一个节点设置 `Label` 为「入口」，第二个为「结束前」。把第二个 `DelayMs` 设为 100。保存并试运行，节点日志应显示两个标签且 `ChipNumber` 为 1。
3. 将第二个节点切换为脚本模式，使用本章的 [第一个脚本](#c-脚本) 重跑。编辑器保存的是脚本文本和同一套节点参数。
4. 在代码调试时，断点依次放在 `FlowDefinitionBuilder.BuildPlan`、`ConfiguredAction.ExecuteAsync` 和自己的 `ExecuteAsync`。Action 未出现在库中时，先检查程序集是否传入 `FlowServiceRegistration.Register`，再核对类型、重复 ID 与 `Scope`。

下表列出动作及参数元数据在编辑器和执行器中的用途。

| 声明 | 行为 |
| --- | --- |
| `[FlowAction("稳定 ID", "动作名")]` | ID 留给配置、曲线和程序识别，界面显示可另外修改。外部程序集通过宿主的注册调用加入目录。 |
| `Scope = Station / Preflight / Shared` | 决定可添加的画布和验证范围。共享 Action 仍需按照调用场景选择数据契约。 |
| `Availability = Production / Demonstration / Unimplemented` | 工位原生演示动作可以运行并标记模拟。当前工位执行器拒绝启用的 `Unimplemented` 动作类型，切换脚本模式也受此检查。正式预检对启用的原生节点要求 `Production`。 |
| `SupportsScript`、`IsCondition` | 分别启用脚本和「不满足」出口。脚本沿用节点所属 Action 的作用域、逐点和曲线元数据。 |
| `PointSource`、`RequiresCurve` | 决定执行器如何展开测点，以及每次测量是否必须提交当前图的曲线。 |
| `Icon`、`IconGeometry`、`IconResource` | 动作可用内置图标、路径数据或本程序集的嵌入 PNG。参照 [动作图标元数据](../../BarChip.Flow/Metadata/FlowActionIcon.cs)。 |
| `[FlowParameter]` | 加在公开可写实例属性上。支持字符串、布尔、枚举、数值和可空值等可转换类型。可用 `Description`、`Order`、`Required`、`DefaultValue`、`Minimum`、`Maximum`。动态下拉用 `OptionsSource`，项目实例为 `flow.signals`。 |
| `BaseAction.Enable` | 节点参数中的 `Enable=false` 由执行计划直接跳过并沿成功出口继续。新增执行开关优先沿用它。 |
| `SingleSuccessOutput`、`DeferredAfterBar` | 分别声明节点仅提供右侧成功出口、整根 Bar 完成后统一执行；配合 `IDeferredBarAction` 由 `OperationExecutionService.ExecuteDeferredActionAsync` 调度，无需修改引擎特判。 |
| `ResultPointSourceId`、`SingleScanOnly` | 声明该 Action 作为测量结果点来源时的 `SourceId` 及固定单次扫描特性，供 `FlowActionMetadataIndex` 与 `OperationChartIdentity.ScanCount` 识别。 |
| `IStationFlowNodeValidator` | 动作实现此契约后，可在 `PrepareStation` 阶段自行校验节点与 `StationTestSettings` 的匹配性。 |
| `ActionTimes` | 逐颗执行器通过这个参数键取得扫描次数，默认 1，允许 1–5；声明 `SingleScanOnly = true` 的动作固定每个节点执行一轮。 |

下例给已从描述器创建的节点赋值。普通数字按不变区域规则转换，枚举按名称配置，可空数值留空时可成为 `null`。以 [FlowParameterDescriptor](../../BarChip.Flow/Metadata/ActionCatalog.cs) 的转换规则为准。

```csharp
node.Parameters[nameof(InspectChipAction.Label)] = "入口";
node.Parameters[nameof(InspectChipAction.DelayMs)] = "100";
node.Parameters[nameof(BaseAction.Enable)] = "true";
```

## 运行数据与参数速查

| 来源 | Action 调用 | 能读到的内容与有效范围 |
| --- | --- | --- |
| 当前节点参数 | `Label`、`DelayMs` 等本类属性，或脚本的 `Parameters["Label"]` | 同一类型的不同节点可以设置不同值，脚本字典的值已转换成声明类型。 |
| 测试计划 | `context.GetCommonSettings<ITestPlanSettings>()` | `CommonTestSettings` 和当前料盒规格的 `ChipsPerBar`。生产、预检、默认工位试运行都提供。 |
| 机台设置 | `context.GetCommonSettings<IMachineTestConfiguration>().MachineTestSettings` | 结束方式、报警、识别、视觉与市电频率。机台所有计划共用，运行启动时取已保存快照。 |
| 工位运行设置 | `context.GetStationSettings<IStationRuntimeSettings>()` | 工位名、温控参数及绑定。也可用 `IStationHardwareBindings` 只依赖设备映射。 |
| 工位流程与评价契约 | `context.GetStationSettings<IOperationStationSettings>()` | 工位流程、温控、设备以及通过 `CreateQualificationPlan()`、`CreateGradePlan()` 构建评价计划。 |
| 当前工位测试条件 | `context.GetData<OperationRunData>().Settings` | LIV、通用计量、光谱、发散角、EA、SOA、IRVR、温度、温度校准及系统校准。全工位参数见下节。 |
| 运行、批次与样片身份 | `context.GetData<OperationRunData>()` | `TestRunId`、`StationId`、`StationName`、`BarId`、`BarName`、`SlotNumber`、`MagazinePosition`、`ChipCount`、`ChipNumber`、`Operator`、`Product`、`Batch`、`Wafer`。 |
| 当前采集身份 | 运行数据的 `CurrentActionId`、`CurrentNodeId`、`ScanNumber`、`CurrentPoint`、`CurrentChartKey` | 普通业务节点期间有效。只有按点展开的调用保证 `CurrentPoint`。 |
| 同 Chip 的前序结果 | 运行数据的 `Result`、`Qualification`、`Grades`、`Passed` | Action 按执行顺序共享。每颗 Chip 开始时重建，后续动作可读取当前 Chip 的已有结果。 |
| 总流程预检 | `context.GetData<ProductionPreflightData>()` | `Stations` 是本次参与的工位快照列表。遍历它获取每个工位身份、温度和设备。总流程无需有单工位的上下文设置。 |
| 引擎上下文 | `context.Process`、`context.Station`、`context.Action`、`context.LastError` | 执行定义、当前包装动作、恢复路线中的最近异常。节点专有身份可从 `FlowNodeExecutionContext.NodeId` 获取。 |

这些泛型入口要求目标类型是引用类型，缺失或类型不匹配时抛出 `InvalidOperationException`。公共参数和工位测试条件按只读快照使用。开始节点每根 Bar/每工位执行一次，早于首颗 Chip。正常结束节点在该工位完成逐颗循环后执行。两者可读取已经准备的配置，写逐点结果和当前曲线应放在业务节点。独立的通用引擎宿主，需要先使用 `WithCommonSettings`、`WithSettings` 和 `RunAsync(data,...)` 提供相应数据。

下列方法体片段读取常用公共和机台设置。

```csharp
var plan = context.GetCommonSettings<ITestPlanSettings>();
var common = plan.CommonTestSettings;
var machine = context.GetCommonSettings<IMachineTestConfiguration>().MachineTestSettings;

var sizeMicrometers = (common.ChipCavityLength, common.ChipWidth, common.ChipThickness);
var alignment = (common.ChipsPerAlignment, common.FirstChipMovePixels);
var marking = (common.MarkNgChip, common.NgMarkOffset);
var chipVoltage = (common.ChipVoltageMinimum, common.ChipVoltageMaximum);
var livCheck = (common.LivConstantCurrentCheckEnabled, common.LivConstantCurrent,
    common.LivConstantCurrentNgMaxVoltage);
var endMode = machine.BarEndMode;
var recognition = (machine.RecognitionMode, machine.ChipIdentifierLength, machine.BarIdentifierLength);
var alarms = (machine.ConsecutiveVoltageFailureLimit, machine.ConsecutiveNgAlarmLimit,
    machine.TrayNoMaterialAlarmEnabled);
var chipExists = (machine.ChipExistsVisionEnabled, machine.ConsecutiveChipRecognitionFailureLimit);
var millisecondsPerNplc = 1000d / machine.LineFrequencyHz;
```

`ChipsPerBar` 取当前已保存料盒规格，生产读取它构建计划。试运行的 `OperationRunData.ChipCount` 默认是 1。通过 [CommonTestSettings](../../BarChip.Common/Models/CommonTestSettings.cs) 和 [MachineTestSettings](../../BarChip.Common/Models/MachineTestSettings.cs) 核对字段单位与验证约束。

## 工位测试参数

以下是原生 Action 方法体片段。需要 `BarChip.Flow.Operation`、`BarChip.Common.Models` 和 `BarChip.Common.Models.Conditions` 命名空间。脚本中将 `context` 改为 `Context`。

```csharp
var run = context.GetData<OperationRunData>();
var station = run.Settings;

// 各索引来自对应节点的参数，从 1 开始。
var liv = station.GetLivCondition(livIndex);
var ea = station.GetEaCondition(eaIndex);
var eaPoints = ea.Points;
var soa = station.GetSoaCondition(soaIndex);
var soaCalculations = (soa.Linearity, soa.Kink, soa.Resistance);
var irScan = station.IrVrCondition.IrScan;
var vrScan = station.IrVrCondition.VrScan;
var irvrPoints = station.IrVrCondition.Points;

var osa = station.SpectralCondition;
var osaRules = osa?.WavelengthDifferenceRules;
var divergence = station.DivergenceCondition;
var ithGroup = liv.Metering.Find(DataType.Ith);
var ithAlgorithm = ithGroup?.Func?.FuncMode;
var vfGroup = liv.Metering.Find(DataType.Vf);
var vfPointPlan = run.PointPlan.Points(VfPoint.SourceId);

var temp = station.TemperatureCondition;
var tempCalibration = station.TemperatureCalibration;
var calibration = station.Calibration;
```

`Find(DataType)` 返回已存在的类别或 `null`。其余计量类别按同样方式替换枚举值。待执行的稳定点可以从 `PointPlan` 取得。例如手工遍历 Vf 的通用 Action 可以调用 `run.RecordPoint(r => r.VfPoints, point, result)`，其中 `point` 必须取自这次 `run.PointPlan`。工位设置便于取得业务选项，测量点快照便于把实际结果绑定回界面配置。参照 [运行参数接入说明](../../BarChip.Flow/运行参数接入说明.md)。

| 从参数对象往下读 | 适合在动作里怎样使用 |
| --- | --- |
| `liv.StartCurrent`、`EndCurrent`、`StepCurrent`、`TimingMode`、`IsPulse`、`PulseWidth`、`PulsePeriod`、`ContinuousPeriod` | 起止与步长是 mA。采集动作应检查扫描方向和点数，并按连续或脉冲模式组装仪表配置。本轮的 `EaBias` 和 `SoaBias` 各有一个模式和对应的电流 mA 或电压 V。 |
| `osa.TestMode`、`AnalysisMode`、`CenterWavelength`、`UseSpan` / `Span`、`UseMask` / `Mask` | DFB 和 FP 的分析参数从工位对象取值。通过 `CurrentPoint.Configuration<SpectralPointCondition>()` 读取点的 `UseResolution` / `Resolution` 和 `UseSensitivity` / `Sensitivity` 或 `VideoBandwidthHz`。组装 `SpectrumSweepSettings` 时，分辨率使用 `ResolutionNm`，灵敏度按实际型号使用 `Sensitivity` 或 `VideoBandwidthHz`。关闭的参数传 `null`。 |
| `ea.ScanEnabled`、`ScanMode`、`StartVoltage`、`EndVoltage`、`StepVoltage`、`LdCurrent`、`Points` | EA 扫描和定点是两套读取路径。做定点计算时按 `PointId` 解析点间引用，名称用于显示。 |
| `soa.Enabled`、`StartCurrent`、`EndCurrent`、`StepCurrent`、`Linearity`、`Kink`、`Resistance`、`Points` | SOA 的计算条件含 `Algorithm` 和 `Basis`，根据区间类型读取 `CurrentStart` / `CurrentEnd` 或 `PowerStart` / `PowerEnd`。定点从 `Points` 的 `Current` 取得。 |
| `irScan.Enabled`、`Start`、`End`、`Step`、`Interval`、`Sampling`、`Integration`，以及 `vrScan` 对应字段 | 分别消费 Ir 和 Vr 的扫描配置。定点由 `irvrPoints` 的 `Type` 和 `Value` 区分，单位以 [IRVR 条件说明](../../BarChip.View/IRVR测试条件说明.md) 为准。 |
| `divergence.Enabled`、`StartAngle`、`EndAngle`、`PeakPowerRatio`、`MovingAveragePoints`、`UseIthOffset` | 读取角度范围与平滑条件。需要 Ith 偏移时，先读取所选 LIV 节点的 Ith，再计算实际 LD 电流并按各启用项读取 EA、SOA 配置。 |
| `vfGroup.ConditionItems`、`ithGroup.Func`，以及其他 `DataType` 下的 `ConditionItems` | 每组条件点保留实际派生类型。单点根据 `AddFunItem.AddMode` 区分定电流和定功率，区间算法按点类型读取 `Start` 和 `End`。结果补偿用消费该测点的写入入口处理。 |
| `temp.Mode`、`TargetTemperature`、`LowerTolerance`、`UpperTolerance` | 温控预检读实际温度并计算允许范围。动作读取的是本次冻结的目标和允许偏差。 |

## 逐 Chip、逐扫描和逐点

执行顺序是「工位开始 → Chip 循环 → 当前节点 → 扫描循环 → 该来源的点循环 → 结束」。每个 Chip 的正常图执行完后形成结果快照并等待提交。工位开始与结束各执行一次。支持 `ActionTimes` 的节点先执行整轮所有点再进入下一轮。若来源配置点全为 `ConditionBaseItem` 或其派生类型，点计划按 `Index` 升序，同索引保留原有顺序。其他来源保留配置集合顺序。`Position` 从 0 开始且连续。改名和重排时保留 `PointId`，让报告、规则和结果仍能找到同一点。

如需让编辑器为某个 Action 显示扫描次数，在类中增加以下属性。执行器已按 `ActionTimes` 展开，方法体每次采集一个 `run.ScanNumber` 和可选 `run.CurrentPoint`。已注册的来源内没有配置测点时，点循环调用零次。通过测点配置和节点日志确认测量是否实际执行。

```csharp
[FlowParameter("执行次数", DefaultValue = 1, Minimum = 1, Maximum = 5)]
public int ActionTimes { get; set; } = 1;
```

### 完整示例 模拟写入 Vf 点

先在通用计量里新增 Vf 点并保存。将下列类放入 `BarChip.Flow/Actions`，在「开始」和「结束」之间加入该节点测试。此例每次只处理执行器已选中的点，写入模拟读数，`Availability` 明确标记为演示。

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using BarChip.Common.Models;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("example.vf-point", "Vf 点编程示例",
    PointSource = VfPoint.SourceId, SupportsScript = true,
    Availability = FlowActionAvailability.Demonstration)]
public sealed class ExampleVfPointAction : BaseAction
{
    public override string Name => "Vf 点编程示例";

    [FlowParameter("模拟电压(V)", DefaultValue = 1.25d, Minimum = 0, Maximum = 10)]
    public double RawVoltage { get; set; } = 1.25;

    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        await context.WaitIfPausedAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var run = context.GetData<OperationRunData>();
        var point = run.CurrentPoint ?? throw new InvalidOperationException("当前没有 Vf 点。");
        var configuration = point.Configuration<ConditionBaseItem>();
        run.RecordPoint(result => result.VfPoints, new VfPoint { Voltage = RawVoltage });
        context.Log($"Chip {run.ChipNumber}，扫描 {run.ScanNumber}，点 {point.Name}，"
            + $"配置索引 {configuration.Index}，点 ID {point.PointId:N}，原始值 {RawVoltage:G} V。");
    }
}
```

`Configuration<T>()` 返回保留真实派生类型的独立副本。光谱点可用 `CustomConditionItem`，针对已知更具体的类型也可以选 `SingleConditionWithIth` 等。写入 `RecordPoint` 会校验来源与点身份，复制结果并补齐 `PointId`。同一结果集合、同一 `PointId` 再次写入会替换原结果，图表仍按扫描号分开。Vf 的线性补偿由写入入口应用一次，原始电压直接传入。依赖 Ith 的 Action 应排在对应 LIV 节点之后。LIV 节点调用 `RecordLivResult` 即可写入 Ith。下游节点按上游 LIV 节点的 ID 从 `run.Result.LivResults` 中读取 Ith。缺测用 `null`，实际为零用 `0d`。见 [LIV 写入与取值](../../BarChip.Flow/运行参数接入说明.md)、[Vf 接入](../../BarChip.View/Vf电压测量点接入说明.md)。

## 设备申请

界面先在「系统配置」建立硬件目录和连接，再在「工位配置」绑定整台设备。绑定由 `Id`、`Key`、`Alias`、`Kind`、`DeviceId` 构成。代码用 `Key`，与现场显示名、目录实体 ID 和驱动通道名分别对应。Key 去除首尾空白后按大小写匹配。同工位同一实际设备保存一条绑定，其多个物理通道由源表用途配置引用。不同工位可绑定同一实际设备，运行时按实际 ID 排队。

原生 Action 构造函数注入 `IStationHardware`。引入 `BarChip.Flow.Extensions` 后可使用设备申请扩展方法，通过租约的 `Device` 属性访问设备。

```csharp
using var source = await hardware.AcquireSourceMeterAsync(context, "smu1", cancellationToken);
context.Log($"smu1 有 {source.Device.ChannelCount} 个通道。");
```

光谱仪、运控、光开关和电开关分别使用 `AcquireSpectrometerAsync`、`AcquireMotionControllerAsync`、`AcquireOpticalSwitchAsync` 和 `AcquireElectricalSwitchAsync`。在 `using` 作用域内完成设备操作。同一操作需要多台设备时，用 `AcquireDevicesAsync` 一次申请全部设备。以下完整类申请两台源表，只读取驱动通道数量，可先用它核对现场绑定。

```csharp
using System.Threading;
using System.Threading.Tasks;
using BarChip.Flow.Extensions;
using BarChip.Hardware.Abstractions;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction("example.inspect-meters", "检查两台源表")]
public sealed class InspectMetersAction(IStationHardware hardware) : BaseAction
{
    public override string Name => "检查两台源表";

    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        using var devices = await hardware.AcquireDevicesAsync(context, cancellationToken,
            (StationDeviceKinds.SourceMeter, "smu1"),
            (StationDeviceKinds.SourceMeter, "smu2"));
        var primary = devices.GetSourceMeter("smu1");
        var secondary = devices.GetSourceMeter("smu2");
        context.Log($"smu1 有 {primary.ChannelCount} 个通道，smu2 有 {secondary.ChannelCount} 个通道。");
    }
}
```

| 设备 | 申请项目 | 从租约读取 |
| --- | --- | --- |
| 源表 | `new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1")` | `devices.GetSourceMeter("smu1")` 返回 `ISourceMeter`。命名通道通过 `Channel("a")` 获取，支持的名称以设备为准。 |
| 光谱仪 | `new StationDeviceRequest(StationDeviceKinds.Spectrometer, "osa1")` | `devices.GetSpectrometer("osa1")` 返回 `ISpectrometer`。 |
| 运动控制 | `new StationDeviceRequest(StationDeviceKinds.MotionController, "motion1")` | `devices.GetMotionController("motion1")` 返回 `ITcpCommunicationClient`。 |
| 光开关 | `new StationDeviceRequest(StationDeviceKinds.OpticalSwitch, "optical1")` | `devices.GetOpticalSwitch("optical1")`，传入有效端口调用 `SelectPortAsync(port, cancellationToken)`。 |
| 电开关 | `new StationDeviceRequest(StationDeviceKinds.ElectricalSwitch, "electrical1")` | `devices.GetElectricalSwitch("electrical1")`，传入有效回路调用 `SelectRouteAsync(route, cancellationToken)`。 |

以上开关 Key 是示例，实际值取工位绑定。固定端口与回路可从同一绑定的 `OpticalPort`、`ElectricalRoute` 属性读取。动作按场景选择生效的路由。`StationDeviceKinds.SourceMeter | StationDeviceKinds.Spectrometer` 作为另一重载的请求时，每种类型在当前工位必须恰好有一台。同类多个设备时，明确请求 Key。租约在 `using` 结束后释放独占权，连接仍由硬件服务持有。把同一动作需要的所有设备放在一次 `AcquireAsync` 中，退出作用域前等待设备操作完成。设备使用教程和驱动契约见 [工位设备配置](../../BarChip.View/硬件配置说明.md) 与 [硬件抽象](../../BarChip.Hardware.Abstractions/README.md)。

## 用途与量程

源表用途配置把 `LdOutput`、`EaOutput`、`FrontMeasurement`、`BackMeasurement`、`DivergenceMeasurement`、`SoaOutput` 映射到工位设备绑定 ID 和从 1 开始的物理通道号。[WithSourceChannelAsync](../../BarChip.Flow/Extensions/StationHardwareExtensions.cs) 在持有整机租约期间执行回调。以下示例中的 `targetAmps` 和 `voltageLimitVolts` 来自当前配方，`SourceMeterMeasurements` 位于 `BarChip.Flow.Measurements`。

```csharp
var source = new SmuSourceSettings(SourceMode.Current, voltageLimitVolts);
var reading = await hardware.WithSourceChannelAsync(context, StationSourceRole.LdOutput,
    (channel, token) => Task.FromResult(
        SourceMeterMeasurements.Measure(channel, targetAmps, source, cancellationToken: token)),
    cancellationToken);
```

需要控制持有源表的范围时，用 `AcquireSourceChannelAsync` 取得租约，在 `using` 作用域内通过 `Device` 访问通道。已一次申请多台设备时，可在已有租约上调用 `GetSourceChannel<IDcSourceChannel>(context, role)` 取得直流输出能力。

需要验证固定量程时，使用 `AcquireAsync` 传入设置了 `Ranges` 的请求。以下写法需要 `Instrument.Models` 和 `BarChip.Flow.Operation`。`livIndex` 来自节点的 LIV 条件索引，从 1 开始对应工位参数页的页签。该组电流档位应选自 `LdOutput` 对应的源表。

```csharp
var (key, _) = context.FindSource(StationSourceRole.LdOutput);
var range = context.GetData<OperationRunData>().Settings.GetLivCondition(livIndex).CurrentRange
    ?? throw new InvalidOperationException("请选择 LIV 电流档位。");
if (range.DeviceKey != key || range.ModelId is null
    || range.RangeId is null || range.CapabilityVersion is null)
    throw new InvalidOperationException("请使用当前 LD 源表重新选择并保存电流档位。");

var request = new StationDeviceRequest(StationDeviceKinds.SourceMeter, key)
{
    Ranges = new[]
    {
        new SourceRangeRequest(SourceRangeRole.Current, range.ModelId, range.RangeId,
            range.CapabilityVersion, range.DecimalValue, range.Unit)
    }
};
using var devices = await hardware.AcquireAsync(context, new[] { request }, cancellationToken);
```

租约入口验证设备、型号、量程 ID、版本、单位、精确值以及档位是否启用和经过驱动确认。申请验证成功后，由 Action 把相应物理量换算成仪表 API 接收的基准单位，配置实际通道。前光/背光档位在仪表侧对应探测电流量程。不要把毫安值直接传给要求 Ampere 的属性，也要把配置时间和仪表 API 的单位核对清楚。通道工作流见 [源与测量设置](../../Instrument/Models/SmuSettings.cs)、[通道能力](../../Instrument/Interfaces/SmuChannelCapabilities.cs)、[SourceMeterMeasurements](../../BarChip.Flow/Measurements/SourceMeterMeasurements.cs)。

下表按当前 [档位同步服务](../../BarChip.View/Services/Devices/SourceRangeSynchronizationService.cs) 列出设置和提供档位的用途。`SourceRangeRole` 描述档位物理量，`StationSourceRole` 描述工位接线用途，两者在申请时各有参数。

| 工位条件字段 | 提供档位的源表用途 | 请求的量程角色 |
| --- | --- | --- |
| `LivCondition.CurrentRange` / `VoltageRange` | `LdOutput` | `Current` / `Voltage` |
| `LivCondition.PowerRange` / `BacklightRange` | `FrontMeasurement` / `BackMeasurement` | `Power` / `Backlight` |
| `DivergenceCondition.PowerRange` | `FrontMeasurement` | `Power` |
| `EaCondition.CurrentRangeSelection` | `EaOutput` | `Current` |
| `SoaCondition.CurrentRange` | `SoaOutput` | `Current` |
| `IrVrCondition.IrScan.CurrentRange`、`VrScan.CurrentRange` / `VoltageRange` | `LdOutput` | `Current`、`Current` / `Voltage` |

### 完整示例 按指定电流采集 Vf

将下列类加入 `BarChip.Flow/Actions/MeasureFixedCurrentVfAction.cs`。测点提供电流或 Ith 偏移，节点的 `LivIndex` 指定读取哪组 LIV 的电流和电压量程。把技术员为当前产品、接线和驱动核对过的值填入配置。`VoltageLimitVolts` 和 `IntegrationNplc` 默认为 0，代码在申请设备前要求它们为正值。

```csharp
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Measurements;
using BarChip.Flow.Operation;
using BarChip.Hardware.Abstractions;
using FlowEngine;
using Instrument.Interfaces;
using Instrument.Models;
using Instrument.Units;

namespace BarChip.Flow.Actions;

[FlowAction("example.fixed-current-vf", "定电流采集 Vf", PointSource = VfPoint.SourceId)]
public sealed class MeasureFixedCurrentVfAction(IStationHardware hardware) : BaseAction
{
    public override string Name => "定电流采集 Vf";

    [FlowParameter("输出电压限制 (V)", DefaultValue = 0d, Minimum = 0, Order = 1)]
    public double VoltageLimitVolts { get; set; }

    [FlowParameter("积分时间 (NPLC)", DefaultValue = 0d, Minimum = 0, Order = 2)]
    public double IntegrationNplc { get; set; }

    [FlowParameter("LIV 条件索引", DefaultValue = 1, Minimum = 1, Order = 3)]
    public int LivIndex { get; set; } = 1;

    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        await context.WaitIfPausedAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var run = context.GetData<OperationRunData>();
        var point = run.CurrentPoint ?? throw new InvalidOperationException("缺少当前 Vf 测点。");
        var condition = point.Configuration<CustomConditionItem>();
        if (condition.AddFunItem?.AddMode is not FuncAddMode.SpecifiedCur)
            throw new InvalidOperationException($"测点 {point.Name} 需要设置为指定电流。");

        // 计量点和 Ith 同用 mA，本例取名为「常温 LIV」的上游节点的结果。
        var currentMa = condition.Value;
        if (condition is SingleConditionWithIth { IthEnable: true })
        {
            var livPoint = run.PointPlan.Points(LivScanResult.SourceId)
                .Single(p => p.Name == "常温 LIV");
            currentMa += run.Result.LivResults.SingleOrDefault(scan => scan.PointId == livPoint.PointId)?.Ith
                ?? throw new InvalidOperationException("请先执行常温 LIV 节点并保存当前 Chip 的 Ith。");
        }
        if (!double.IsFinite(currentMa) || currentMa <= 0
            || !double.IsFinite(VoltageLimitVolts) || VoltageLimitVolts <= 0
            || !double.IsFinite(IntegrationNplc) || IntegrationNplc <= 0)
            throw new InvalidOperationException("目标电流、电压限制和积分时间必须为有限正数。");

        var station = context.GetStationSettings<IStationHardwareBindings>();
        var (binding, position) = station.FindSource(StationSourceRole.LdOutput)
            ?? throw new InvalidOperationException("请设置 LD 输出设备和物理通道。");
        var liv = run.Settings.GetLivCondition(LivIndex);
        var currentRange = RequireRange(liv.CurrentRange, binding.Key, SourceRangeRole.Current);
        var voltageRange = RequireRange(liv.VoltageRange, binding.Key, SourceRangeRole.Voltage);
        var sourceRangeAmps = UnitCatalog.ParseValue(currentRange.Value, currentRange.UnitCode,
            QuantityKind.ElectricCurrent).In(UnitId.Ampere).Value;
        var voltageRangeVolts = UnitCatalog.ParseValue(voltageRange.Value, voltageRange.UnitCode,
            QuantityKind.Voltage).In(UnitId.Volt).Value;
        var targetAmps = new PhysicalValue((decimal)currentMa, UnitId.Milliampere).In(UnitId.Ampere).Value;
        if (targetAmps > sourceRangeAmps)
            throw new InvalidOperationException("目标电流超出已选择的源量程。");

        var request = new StationDeviceRequest(StationDeviceKinds.SourceMeter, binding.Key)
        {
            Ranges = new[] { currentRange, voltageRange }
        };
        using var devices = await hardware.AcquireAsync(context, new[] { request }, cancellationToken);
        var channel = devices.GetSourceMeter(binding.Key).Channel(position);
        var source = new SmuSourceSettings(SourceMode.Current, VoltageLimitVolts)
        {
            SourceRange = (double)sourceRangeAmps
        };
        var measurement = new SmuMeasurementSettings
        {
            VoltageRangeVolts = (double)voltageRangeVolts,
            Nplc = IntegrationNplc
        };

        var reading = SourceMeterMeasurements.Measure(channel, (double)targetAmps, source, measurement, cancellationToken);
        var rawVoltage = reading.VoltageVolts;
        run.RecordPoint(result => result.VfPoints, new VfPoint { Voltage = rawVoltage });
        context.Log($"{binding.Key}/{channel.Name}，{point.Name}，{currentMa:G} mA，原始值 {rawVoltage:G} V。");
    }

    private static SourceRangeRequest RequireRange(InstrumentRange? range, string key, SourceRangeRole role)
    {
        if (range is null || range.DeviceKey != key || range.ModelId is null
            || range.RangeId is null || range.CapabilityVersion is null)
            throw new InvalidOperationException($"请在当前 LD 源表上重选并保存 {role} 档位。");
        return new SourceRangeRequest(role, range.ModelId, range.RangeId,
            range.CapabilityVersion, range.DecimalValue, range.Unit);
    }
}
```

1. 在「系统配置」连接源表。在工位设置设备绑定及 `LdOutput`，核对物理通道号。在 LIV 条件中为这台源表选择电流和电压档位。
2. 在 LIV 条件的计量点区添加指定电流 Vf 点。启用 Ith 偏移时，将 Vf 节点放在名为「常温 LIV」的上游节点之后。指定功率点需要依据已采集的功率与电压曲线作插值或按实际业务定义取值，这个定电流节点会明确拒绝该模式。
3. 在工位流程加入新节点，配置 LIV 条件索引、电压限制和积分时间。积分时间直接输入 NPLC，若配置/协议给的是测量时间 `t` 毫秒，换算为 `t × LineFrequencyHz / 1000` 后再校对驱动范围。脉冲或扫描对应 [SmuPulseSettings 和 SmuSweepSettings](../../Instrument/Models/SmuSequenceSettings.cs)。
4. 切到试运行检查设备、通道、测点和原始读数日志。`RecordPoint` 保留本轮次的 `PointId` 并应用 Vf 点补偿。进入生产后可在同一工位关联该点的合格规则、分档和 CSV 列，检验最终保存的是补偿结果。遇到量程校验失败，检查保存的设备及型号后重新选择档位。

## C# 脚本

在第一个示例节点启用脚本并保存以下内容。脚本可用 `Run` 读取工位运行数据，用 `AcquireDevicesAsync` 申请设备，也可通过 `Context`、`Parameters`、`Hardware` 和 `CancellationToken` 访问完整接口。未预导入的命名空间可显式引用，例如 `Instrument.Models`。

```csharp
await Context.WaitIfPausedAsync(CancellationToken);
CancellationToken.ThrowIfCancellationRequested();
var delay = (int)Parameters["DelayMs"]!;
var label = (string)Parameters["Label"]!;
Context.Log($"{label}：工位 {Run.StationName}，Chip {Run.ChipNumber}。");
if (delay > 0)
    await Task.Delay(delay, CancellationToken);
```

另一个例子展示在支持脚本的工位节点获取源表与光谱仪。字面量 Key 便于编辑器从语法识别设备需求。变量或计算得到的 Key 仍由运行时校验。顶层用带作用域的 `using (...) { ... }` 释放租约。脚本应粘贴到与其业务作用一致的节点，带 `RequiresCurve` 的采集节点还要提交曲线。

```csharp
var requests = new[]
{
    new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1"),
    new StationDeviceRequest(StationDeviceKinds.Spectrometer, "osa1")
};
using (var devices = await AcquireDevicesAsync(requests))
{
    var meter = devices.GetSourceMeter("smu1");
    var optical = devices.GetSpectrometer("osa1");
    Context.Log($"源表通道 {meter.ChannelCount}，光谱仪 {optical.GetType().Name}。");
}
```

Monaco 与 WebView2 提供编辑、诊断展示，Roslyn 在应用进程内执行已保存脚本。脚本可造成真实设备或文件副作用，试运行也会执行它主动调用的代码。编译诊断与实际引用列表见 [脚本服务](../../BarChip.Flow/Scripting/CSharpScriptService.cs)、[脚本设备分析](../../BarChip.Flow/Scripting/StationDeviceUsage.cs)、[脚本编辑器 VM](../../BarChip.View/ViewModels/FlowScriptEditorViewModel.cs)。

## 控制流与工位信号

在工位流程加入「条件判断」，切到脚本模式，将它放在已有 Ith 结果的节点之后。下例把 `Value` 当作允许开关，同时要求上游写入了 Ith。连上「满足」和「不满足」两个出口。若分支仅用于补充操作，两个出口都应在到结束前回到主线。

```csharp
CancellationToken.ThrowIfCancellationRequested();
var run = Context.GetData<OperationRunData>();
var enabled = Parameters["Value"] is true;
var point = run.PointPlan.Points(LivScanResult.SourceId)
    .SingleOrDefault(p => p.Name == "常温 LIV");
var found = point is not null
    && run.Result.LivResults.SingleOrDefault(scan => scan.PointId == point.PointId)?.Ith is { } ith
    && double.IsFinite(ith);
Context.SelectOutput(enabled && found ? FlowOutput.Success : FlowOutput.ConditionNotMet);
```

- 默认出口为 `Success`。条件节点可在条件失败时 `context.SelectOutput(FlowOutput.ConditionNotMet)` 并返回。异常由执行器处理，会按配置进入 `Error` 连线，恢复 Action 可用 `context.LastError` 查看前序异常。
- 如果不满足或异常分支回到成功主路径，工位可以继续当前 Chip。该分支直接到结束会提前结束当前 Bar 工位流程。预检一旦经过失败分支，即使汇合仍拒绝放行。需要主动终止时调用 `context.EndFlow("具体原因")` 并立即从当前方法返回。
- 暂停为协作式，在循环或下一条设备操作之前调用 `WaitIfPausedAsync(token)`。停止信号向所有可取消的异步方法传播。对 `OperationCanceledException` 保持取消语义。已开始的设备输出在清理路径停止，`using` 保证归还设备租约，二者由不同层负责。
- `WaitSignalAction` 在本工位声明 `SignalName`，`InitialPermit=true` 提供一次初始许可，`TimeoutMilliseconds=0` 表示无限等待。 `PublishSignalAction.Target` 选择目标工位的等待项，保存为「工位 GUID/信号名」。一次许可消费一次，后续线程通过取消、超时或发布继续。每颗 Chip 到达节点时执行一次。
- 独立工位 A 可在成功采集之后发送 `B/已就绪`，工位 B 在采集前等待「已就绪」。保存两张工位图并给等待设置有限超时，从生产页启动参与工位验证。含跨工位信号的组由共享会话管理，组内异常或取消可能唤醒并终止关联等待。排查机器人依次搬运时，核对料序与信号生产者的先后。

见 [工位协作与分支](../../BarChip.Flow/工位协作与分支流程.md)、[FlowSignalSession](../../BarChip.Flow/Runtime/FlowSignalSession.cs)、[引擎控制](../../FlowEngine/ProcessExecutionControl.cs)。

## 曲线与图片

同一个节点可以提交多个通道。下列片段放在 `ExecuteAsync` 中已获得采样数组的位置。`currentMa`、`voltages`、`powers` 是同长度的 `double[]`。

```csharp
var run = context.GetData<OperationRunData>();
run.RecordCurrentCurves(currentMa, new[]
{
    new OperationCurveChannel("voltage", voltages),
    new OperationCurveChannel("po", powers)
});
```

流式数据用 `AppendCurrentCurvePoint` 或 `AppendCurrentCurvePoints`。批量 API 还能为多个 Y 通道共用一个 X 数组。例如 IRVR 输出 `reverseCurrent`，X 为 V，模拟 Y 为 μA。要求 `RequiresCurve=true` 时，每次采集需要在 `CurrentChartKey` 对应的图提交数据。后续节点可用已完成的图名或采集时保留的键定位。下例的保存路径由调用方提供。

```csharp
var current = run.SaveChartImage(imagePath, width: 1200, height: 720, format: "png");
var earlier = run.SaveChartImage(earlierPath, chartName: "Liv曲线",
    nodeName: "第二次LIV采集", scanNumber: 1, format: "png");
```

第一行放在当前采集发布曲线之后。第二行可放后续节点，条件是该名称及筛选参数唯一命中当前 Chip 已提交的图。需要时还可用 `pointName` 或第一个重载的 `chartKey`。图片默认 500 × 300、JPG，支持 `jpg`、`jpeg`、`png`、`bmp`、`webp`、`svg`。已有扩展名要匹配格式，重复路径会覆盖。批量生成使用轮次、工位、Chip、节点和测点组成唯一文件名。详见 [结果与图表](05-结果图表分档与报告.md)。

## 内置动作目录

| 动作 ID | 当前实现 |
| --- | --- |
| `builtin.start`、`builtin.end` | 两种流程的可脚本化边界，见 [开始](../../BarChip.Flow/Actions/StartAction.cs)、[结束](../../BarChip.Flow/Actions/EndAction.cs)。 |
| `builtin.condition` | 按 `Value` 参数选择出口，可用脚本计算条件。见 [ConditionAction](../../BarChip.Flow/Actions/ConditionAction.cs)。 |
| `builtin.liv` | 原生演示，生成 `voltage`、`po`、`im`、`se`、`rd` 与当前节点的 Ith，每颗 Chip 到达该节点时执行一次。见 [LivScanAction](../../BarChip.Flow/Actions/LivScanAction.cs)。 |
| `builtin.osa` | 原生演示，按 `ActionTimes × osa` 点产生 `intensity` 和 `OsaPoints`。中心波长属性已声明，当前原生模拟曲线的峰位由模拟器及点顺序决定。见 [OsaScanAction](../../BarChip.Flow/Actions/OsaScanAction.cs)。 |
| `builtin.irvr` | 原生演示，以模拟序列流式追加 `reverseCurrent`。真实 IR/VR 扫描需消费对应条件。见 [IrVrAction](../../BarChip.Flow/Actions/IrVrAction.cs)。 |
| `builtin.wavelength-difference` | 后置动作，按规则的两个点 GUID 取最后写入的中心波长相减，缺测结果保留为 `null`。见 [WavelengthDifferenceAction](../../BarChip.Flow/Actions/WavelengthDifferenceAction.cs)。 |
| `builtin.grade` | 显式执行数据合格判定与分档。生产逐颗收尾只自动计算分档，OK/NG 由流程写入或通过此节点显式评价。见 [GradeChargeAction](../../BarChip.Flow/Actions/GradeChargeAction.cs)。 |
| `builtin.wait-signal`、`builtin.publish-signal` | 工位协作的等待和发送动作。 |
| `builtin.csv-export` | 记录流程实际经过的导出请求，正常完成 Bar 后导出聚合报告。见 [CsvExportAction](../../BarChip.Flow/Actions/CsvExportAction.cs)。 |
| `builtin.upload.mes` | MES 演示占位。见 [UploadMesAction](../../BarChip.Flow/Actions/UploadMesAction.cs)。 |
| `builtin.ea`、`builtin.monitor`、`builtin.csv-sourceData` | 当前标记为 `Unimplemented`。开发相应业务时，用已实现的 Action ID 添加到工位流程。分别见 [EA](../../BarChip.Flow/Actions/EaScanAction.cs)、[运控](../../BarChip.Flow/Actions/MonitorAction.cs) 与 [原始数据](../../BarChip.Flow/Actions/SourceDataExportAction.cs)。 |
| `preflight.hardware-connection`、`preflight.temperature`、`preflight.organize-startup` | 总流程默认三个节点，依次检查连接、温度及放行前连接状态。 |

`RepeatLogAction` 位于构建排除的 `Examples`，`DualSourceAccessAction` 保留为设备接入示例。需要注册示例时，使用唯一 Action ID 和声明特性。
