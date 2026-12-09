# 工位流程配置

`FlowNode.Clone()` 和 `FlowConfiguration.Clone()` 复用 Common 的 `DataSnapshot.Copy`，自动递归复制所有可写属性、节点、连线和参数字典。新增配置字段无需扩展逐项赋值；空集合和空参数字典仍整理为空实例，集合中的空节点、空连线保留给原有校验处理。

## 类库目录与宿主边界

本类库依赖 [FlowEngine](../FlowEngine/README.md)。`FlowEngine` 提供 Action 接口、运行上下文、工位顺序执行和暂停／停止控制。`BarChip.Flow` 在此基础上校验和编排流程图，处理出口选路、逐颗 Chip 执行和生产业务。

流程配置位于 `Configuration`，动作目录位于 `Metadata`，脚本位于 `Scripting`，构建与共享运行服务位于 `Runtime`，生产执行及运行数据位于 `Operation`；命名空间与目录一致。`Actions`、`Measurements`、`Export` 分别承载业务动作、仪器测量组合和报告导出。

`Runtime/FlowRuntimeServices` 由生产和试运行共用。`Operation/OperationExecutionService` 通过 `IOperationStationSettings` 读取工位流程与判定计划。图标定义位于 `Metadata/FlowActionIcon.cs`，WPF 适配位于 `BarChip.View/ViewModels/Flow/FlowActionIconSource.cs`，Prism 组合入口位于 `BarChip.View/Profiles/FlowServiceRegistration.cs`。

总流程和工位流程使用 [IStationRuntimeSettings](Runtime/IStationRuntimeSettings.cs) 读取工位快照中的工位身份、设备绑定和温度条件。工位流程的 `IOperationStationSettings` 继承这个接口。

第一次扩展可从[完整 Action 示例](../PROJECT_GUIDE.md#11-新增-action-并接入曲线)开始，结合[运行参数接入](运行参数接入说明.md)、[工位协作与分支](工位协作与分支流程.md)、[生产运行与追溯](生产运行与追溯.md)以及[Action 与外部获取设备及系统参数全指南](../manual/编程手册/10-Action与外部获取设备及系统参数全指南.md)阅读。`Actions/` 目录下 10 个预置业务 Action 均已提供系统参数读取与设备绑定（含未配置举例）的试运行示例。

## 编辑入口

入口：**参数设置 → 选中工位 → 流程配置**。先从左侧拖入 Action，再把开始节点右侧端口连接到 Action 左侧端口，依次连接到结束节点。连线决定执行顺序，与坐标、保存文件中的数组顺序无关。

- 左侧 Action 库和右侧属性是独立浮层，可以同时展开或分别收起，不占画布布局列。库默认展开，点击库中 Action 查看由特性提供的用法说明。
- 节点选中后显示端口及四角尺寸手柄；输入为左侧空心圆，输出为右侧实心三角。拖动四角调整大小，尺寸随工位配置保存。连接过程中会临时显示其它节点的端口。
- 默认使用“指针”：拖入 Action 创建节点，拖动画布节点移动已有节点。工具栏“手形”切换为左键平移，鼠标即使按在节点、端口或连线上也不会选中或修改元素。再次点击手形或点击指针退出。
- 手形模式下可搜索 Action 和查看用法；新增节点请先切回指针。进入手形会取消连接预览、清除选择并收起属性。Esc 只结束本次平移，保留手形模式；工位切换和离开页面也会结束拖动。
- 滚轮始终以鼠标为中心缩放；指针模式保留右键／中键平移。工具栏的图标可悬停查看功能，当前工具及浮层开关显示选中状态。
- 底部工具栏始终居中，两侧浮层只覆盖其上方画布；浮层开关不会移动或挤压工具栏。工具和浮层状态不写入工位文件，不触发未保存提示；画布视角仍随工位保存。
- 属性栏以浮层抽屉从右向左滑出，开关时画布尺寸、缩放与视角保持不变。右上角“×”或 Escape 可收起；点击节点或底部“属性”按钮重新展开。点击空白处取消选择并收起属性。
- 选中连线会加粗并显示两端热点，起点保留对应出口的符号和颜色，终点为输入圆圈；拖动到其它节点／对应端口即可改接。普通节点右侧为蓝色继续出口，底部为红色 ! 处理出口；条件节点右侧以绿色 ✓、橙色 ✕ 区分，连线同步使用实线、虚线和点线，输入允许多线汇合；禁止自连与环。无效落点、空白处松手或 Escape 取消时保留原连接。
- 选中节点或连线后按 Delete，或点击“删除选中”。开始和结束节点不能删除。
- “校验流程”检查完整路径、参数与 C# 编译错误，点击问题可以定位节点。
- 可以保存未完成的草稿，但草稿不能转换为可执行流程。
- 工位流程随测试计划的 `Condition` 片段保存。有修改时统一保存按钮显示提示，仅打开页面不会自动写文件。

## 开始与结束处理

开始、结束有各自的默认 Action 类：[StartAction.cs](Actions/StartAction.cs) 和 [EndAction.cs](Actions/EndAction.cs)。直接在各自的 `ExecuteAsync` 中编写初始化、结果整理等业务处理；可像普通 Action 一样通过构造函数注入服务、用 `[FlowParameter]` 声明参数。这两个类目前保留空实现，避免擅自执行设备操作。它们随流程自动提供，不在 Action 库中重复添加。

`[FlowAction]` 的 `Scope` 控制动作可在哪张图编排，默认 `Station`（工位流程），可设为 `Preflight`（启动预检）或 `Shared`（两张图）。[启动预检说明](../BarChip.View/总流程控制说明.md)包含失败分支、共享动作和 Action 内部调用的示例。

选中“开始”或“结束”，可修改名称，在属性栏的“处理 Action”中改选已注册的自定义 Action 并填写参数，或将执行方式切换为“C# 脚本”后点击“编辑 C# 脚本…”。脚本可直接访问 `Context`、工位设备服务和 `CancellationToken`，通过 `Parameters` 读取所选 Action 的参数，并替代该 Action 执行。

执行顺序为 **开始处理一次 → 每颗 Chip 按所选出口遍历中间节点 → 结束处理一次**。信号和条件节点同样按每颗 Chip 执行，无执行阶段配置。正常到达结束和 `Context.EndFlow(reason)` 主动提前结束均执行结束处理一次；未处理失败、手动停止时跳过。结束处理自身失败则本次流程失败。设备资源应在对应动作的 `using` / `finally` 内释放。

新流程默认绑定 `builtin.start` / `builtin.end`。开始和结束各一个，不能删除，也可直接相连。参数、脚本和出口连线随工位保存，执行前统一校验并捕获快照。

## 工位协作与分支

添加“等待信号”声明本工位信号和初始许可，添加“发送信号”选择 `目标工位 / 信号名`。同名信号按工位隔离，许可一次领取，先发后等也有效。生产在同一料盒内共享会话，故障或停止使相关组失效，相关工位停止后下次“开始”自动恢复初始许可；试运行可手动发送隔离的测试信号。

“条件判断”支持固定布尔值或脚本 `Context.SelectOutput(FlowOutput.Success/ConditionNotMet)`。异常路线读取 `Context.LastError`；未连接异常出口仍失败。主动提前结束使用 `Context.EndFlow("原因"); return;`，生产返回“提前结束”，不补记未测 Chip、不自动导出不完整报告。配置示例、逐颗执行规则及维护入口见 [工位协作与分支流程](工位协作与分支流程.md)。

CSV 是完整 Bar 的延迟收尾节点，只提供右侧继续出口。导出失败记录错误及轮次 ID，已完成的测量结果仍可追溯。

## 在编辑器中试运行

底部工具栏的三角图标是 **“试运行当前工位（真实设备）”**，方形图标为停止，日志图标开关运行面板。点击试运行时先校验连线、参数及脚本；校验失败不会执行任何节点。执行的是当前工位的**未保存编辑快照**，无需先保存，期间继续编辑不会改变正在执行的配置。

运行使用已有 `ProcessRunner`：原生节点通过 Prism 瞬态解析 Action 并赋予参数；脚本节点只执行 C# 脚本。需要硬件的动作使用工位快照绑定的源表／光谱仪服务，未连接、未绑定或缺少驱动会显示错误，不自动连接设备。LIV 和 OSA 当前生成模拟曲线，声明为 `Demonstration`。测试操作页的「记录为模拟」决定轮次的统计类别。OSA 模拟不申请设备租约。EA 动作仍为空实现，具体状态以各 Action 源码为准。

节点和底部停靠面板显示待执行、等待信号、执行中、已完成、失败、已停止、未执行状态。面板按拓扑顺序列出全部分支，包括开始、结束节点；点击条目可定位，同名节点通过 ID 区分。未选路线标记未执行。试运行面板保留最近 500 条操作消息，异常详情记录在应用日志文件。收起面板后试运行继续执行。状态和日志不保存到工位文件。

动作出错时，`ConfiguredAction` 上报一条带动作耗时的 `Failed`。`FlowExecutionPlan` 处理同一个异常时沿已有异常出口选路，逐点回调或出口校验自身出错时由执行计划补报 `Failed`，耗时从本次节点执行开始计算。独立的结束处理也通过 `ConfiguredAction` 上报自身失败。

停止、切换／删除当前工位、离开页面都会请求协作取消。当前操作真正退出前仍显示“正在停止”，不能再次启动；`using` 释放设备使用权后才能被其他流程使用。不响应令牌的脚本、同步设备 I/O 无法被强制终止。历史日志保留运行时工位名称，旧运行的回调不会更新新工位的节点。

默认业务数据是每次独立创建的 `OperationRunData`，带一颗试运行 Chip 和独立配置快照 `Settings`。`CreateRunner` 的试运行模式复用生产的逐颗、扫描及测量点执行器，Action 可直接读取当前点条件和前序计算结果；试运行跳过自动分档／合格计划校验及最终判定，显式配置的判定节点仍按流程执行。记录不提交数据库或生产统计；经过内置 CSV 节点时记录跳过日志，不调用报告导出器。

```csharp
var liv = Run.Settings.GetLivCondition((int)Parameters["Index"]);
var ith = liv.Metering.Find(DataType.Ith);
// 在 LIV 节点内，框架用当前节点 ID 保存结果。
Run.RecordLivResult(new LivScanResult { Ith = 30d });
```

脚本用 `Run.Settings` 读取本任务的工位条件，用 `Run.Result` 读取当前 Chip 的结果。C# Action 用 `context.GetData<OperationRunData>()` 取得同一运行数据。宿主工位和公共配置仍可从 `Context` 查询。各组参数、当前点匹配和维护步骤见 [运行参数接入说明](运行参数接入说明.md)。

如果图节点要通过 `context.GetData<YourData>()` 读取自定义试运行数据，在应用注册阶段提供 `IFlowRunDataFactory`，每次返回新的业务数据。工厂优先于宿主提供的默认数据。返回 `OperationRunData` 时使用逐颗执行器，返回其他类型时使用通用图执行。

```csharp
public sealed class YourData { public string SampleId { get; set; } = ""; }
public sealed class TrialDataFactory : BarChip.Flow.Runtime.IFlowRunDataFactory
{
    public object CreateData() => new YourData { SampleId = "manual-trial" };
}
// 在 App.RegisterTypes 中注册；CreateData 在运行工作线程调用。
containerRegistry.RegisterSingleton<BarChip.Flow.Runtime.IFlowRunDataFactory, TrialDataFactory>();
```

Action 工厂、业务数据工厂及脚本都不应直接操作 WPF 控件；需要 UI 时由服务显式调度。试运行只运行选中的一个工位，不启动整条生产流程。

## 源表测量组合

`SourceMeterMeasurements.Measure(channel, level, source, measurement, cancellationToken)` 组合直流加电、一次 I/V 采样及关断确认，返回有符号的 `SmuReading`。`WithDcOutputAsync` 保持偏置直到回调采集完成，两者都会在返回前确认关断。操作失败时，可能同时保留 `OutputShutdownError` 和 `OutputOffConfirmed` 异常数据。已有整机租约时，用 `lease.GetSourceChannel<TChannel>(context, role)` 按工位用途取得通道并检查所需能力。源表的脉冲和扫描能力见 [Instrument](../Instrument/README.md#源表通道能力)。

测量失败时保留原异常，停止失败附在 `Exception.Data["OutputShutdownError"]` 中。`MeasureDarkCurrent` 将电压偏置和电流测量组合在流程层，返回有符号的 A。LIV、发散角等组合继续放在流程层，现有生产 Action 本轮未接入完整实测算法。

调用前先取得整机租约，在归还租约前完成读取及停止；不要在通道运行期间插入裸查询。PSS 只提供原始命令，不能调用尚未确认的通道能力。参数及 Action 示例见 [设备开发指南](../docs/工位设备与流程开发指南.md)。

## 新增 Action

### CSV 报告数据

CSV 使用任务已有的参数和完成记录。公共数据契约位于 Common，`CsvReportData` 在导出前把文件公共信息和每颗 Chip 的工位结果转换为通用 CSV 输入。Flow 引用 Common 与 FileOperation，不引用 View。

`CsvExportAction` 通过构造函数注入 `ICsvReportExporter`，执行时直接调用导出服务：

```csharp
var data = context.GetData<OperationRunData>();
await exporter.ExportAsync(data.CsvTemplate!, data.CsvReport!, cancellationToken);
```

App 将 `ICsvTemplateProvider → 当前型号 CsvTemplateStore`、`ICsvDocumentExport → CsvExport`、`ICsvReportExporter → CsvReportExporter` 注册为单例。服务只保存服务依赖；模板和报告数据由当前任务传入。Action 按节点独立创建。

生产启动时捕获人员、产品、批次、晶圆及型号信息，并冻结报表模板。图遍历经过声明了 `DeferredAfterBar = true` 的内置节点（如 `CsvExportAction`）时，通过 `OperationRunData.RegisterDeferredAction` 记录延迟请求。当前 Bar 的测试和结束动作完整成功后，`ProductionRunCoordinator` 通过 `OperationExecutionService.ExecuteDeferredActionAsync` 调用 `IDeferredBarAction.ExecuteAfterBarAsync`，读取本轮已提交的工位结果并由报告导出器生成一次 CSV。[延迟动作契约](Operation/FlowActionContracts.cs) / [生产运行协调器](../BarChip.View/Services/Operation/ProductionRunCoordinator.cs)

依次模式包含本任务各工位结果；独立模式只导出当前任务的工位结果，不等待其他任务或借用旧记录。模板中未参与工位的列留空。多个启用的 CSV 节点只选择实际经过的首个；未选分支中的节点不导出。提前结束、停止、测试失败或结束动作失败时不执行 CSV 收尾。

动作库显示名为“CSV 数据导出”，Id 为 `builtin.csv-export`，类名为 `CsvExportAction`。导出使用「系统配置 → 数据存储」中已保存的本机目录，启用服务器目录时复制同一份文件。文件名带独立标识，复测使用独立文件。导出失败记录日志，生产库保存的轮次与结果保留。试运行经过内置 CSV 节点时记录跳过日志。详见[模板字段与数据填充](../BarChip.View/模板字段与数据填充说明.md)。
### 注册与编写

需要访问工位选择的源表或光谱仪时，参阅 [工位设备与流程开发指南](../docs/工位设备与流程开发指南.md)。其中包含公共接口、项目依赖、Prism 注入、工位快照、双设备独占申请、脚本用法和可编译示例。

1. 在业务类库添加具体类，引用 `FlowEngine` 并实现 `IFlowAction.ExecuteAsync(IProcessContext, CancellationToken)`。通过 `context.GetData<T>()` 读取业务数据。图执行传入 `FlowNodeExecutionContext`，`FlowAction<TData>` 适用于直接接收 `ProcessContext<TData>` 的顺序 Runner。
2. 在类上标记 `[FlowAction]`，在需要编辑的公开属性上标记 `[FlowParameter]`。
3. 在 `FlowRuntimeModule.RegisterTypes` 中已有的 `FlowServiceRegistration.Register` 调用中追加 `typeof(你的Action).Assembly`，不要额外调用一次 Register 覆盖现有目录。
4. 重新编译启动，在 Action 库搜索、拖入、连线并校验，最后点击原有“保存”按钮。

下面的完整例子可复制到已登记的业务程序集。源文件见 [RepeatLogAction.cs](Examples/RepeatLogAction.cs)。

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using FlowEngine;

namespace FlowActionExamples;

// 将此文件复制到已注册的业务程序集即可展示；文档目录本身不注册为内置 Action。
[FlowAction("example.repeat-log", "重复写日志",
    Display = "按指定间隔写入日志，支持暂停和取消。选择脚本后跳过本类执行逻辑。",
    IconGeometry = "M2,1 H14 V17 H2 Z M5,5 H11 M5,9 H11 M5,13 H9",
    SupportsScript = true)]
public sealed class RepeatLogAction : IFlowAction
{
    public string Name => "重复写日志";

    [FlowParameter("消息", Description = "每次写入的文本。", Required = true, DefaultValue = "示例消息", Order = 0)]
    public string Message { get; set; } = "示例消息";

    [FlowParameter("次数", Description = "1 至 10 次。", DefaultValue = 1, Minimum = 1, Maximum = 10, Order = 1)]
    public int Count { get; set; } = 1;

    [FlowParameter("间隔 (ms)", DefaultValue = 100, Minimum = 0, Maximum = 60000, Order = 2)]
    public int IntervalMs { get; set; } = 100;

    [FlowParameter("启用", DefaultValue = true, Order = 3)]
    public bool Enabled { get; set; } = true;

    [FlowParameter("级别", DefaultValue = FlowLogLevel.Information, Order = 4)]
    public FlowLogLevel Level { get; set; } = FlowLogLevel.Information;

    [FlowParameter("附加数值", Description = "可不填；填写时以小数点表示小数。", Minimum = 0, Maximum = 100, Order = 5)]
    public double? Value { get; set; }

    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enabled) return;
        for (var i = 0; i < Count; i++)
        {
            await context.WaitIfPausedAsync(cancellationToken);
            context.Log(Value is { } value ? $"{Message}：{value}" : Message, Level);
            if (i + 1 < Count) await Task.Delay(IntervalMs, cancellationToken);
        }
    }
}
```

扫描不会创建 Action 实例或调用设备，未标记、抽象、开放泛型和非 Action 类型不会展示。每个具体派生 Action 都应标记自己的 `[FlowAction]`，类特性不从基类继承。

### 类特性与图标

| 成员 | 定义与约定 |
| --- | --- |
| `Id`（构造参数） | 唯一稳定标识，例如 `my-product.acquire`，区分大小写。发布后保持不变。 |
| `Name`（构造参数） | Action 库名称和新节点的默认名称；节点名称可以独立修改。 |
| `Display` | 用法说明，用于库详情、搜索、节点图标的悬浮提示和脚本编辑器提示。 |
| `IconGeometry` | 可选的 WPF 路径数据字符串，由界面以主题色描边，按图标尺寸等比缩放。不是完整 SVG 文档。 |
| `IconResource` | 可选 PNG 嵌入资源的完整名称，从此 Action 类型所在的程序集加载。 |
| `Icon` | 兼容原用法：`Clock`、`Log`、`Action`。 |
| `SupportsScript` | 默认 `false`；为 `true` 时允许节点在内置执行与 C# 脚本之间切换。 |

`Metadata/FlowActionIcon` 依次选择非空 `IconGeometry`、`IconResource` 和 `Icon`，内置图标的路径也在这里维护。View 的 `ViewModels/Flow/FlowActionIconSource` 负责解析路径、读取 PNG 和缓存结果。解析失败会记录诊断并显示通用图标，动作仍可发现和执行。动作库和画布复用解析结果，矢量随主题变色，PNG 保持原图颜色。

使用图片时，将 PNG 放到 Action 项目的 `Icons` 目录，并在该项目 `.csproj` 中添加：

```xml
<ItemGroup>
  <EmbeddedResource Include="Icons\Acquire.png" LogicalName="MyProduct.Actions.Icons.Acquire.png" />
</ItemGroup>
```

然后在 Action 特性中设置（不要同时填写矢量路径）：

```csharp
[FlowAction("my-product.acquire", "采集",
    Display = "采集设备数据并写入当前物料。",
    IconResource = "MyProduct.Actions.Icons.Acquire.png")]
```

资源名称区分大小写，必须和 `LogicalName` 一致。使用 **EmbeddedResource**，不是 WPF 的 Resource／Content；不需要给业务类库引入 WPF，也不填写磁盘路径或网址。

### 如何定义可编辑属性

属性必须有公开 getter 和 setter，不能是索引器、静态成员或字段。未标记的属性不会出现在编辑器，也不会被流程参数赋值；设备服务应使用构造函数注入。

| `FlowParameter` 成员 | 作用 |
| --- | --- |
| `Title`（构造参数） | 属性栏显示标题，布尔参数直接作为复选框文字。保存键使用 C# 属性名。 |
| `Description` | 参数的悬浮提示，可写单位、范围或业务用途。 |
| `Order` | 从小到大排列，默认 0；相同顺序按属性名称排列。 |
| `DefaultValue` | 新节点及缺少该键时使用的默认值。使用对应常量或可转换的文本，并与属性初始化值保持一致。Action 扫描不读取属性初始化器。 |
| `Required` | 默认 `false`。必填参数拒绝空文本和纯空白，`false` 和 `0` 都是有效值。 |
| `Minimum` / `Maximum` | 数值的闭区间校验，默认无限制。 |
| `OptionsSource` | 使用宿主提供的动态下拉选项。现有 `flow.signals` 用于发送信号动作的目标信号。 |

| C# 类型 | 编辑及转换 |
| --- | --- |
| `string` | 文本输入；未设置默认值时为 `""`。 |
| `byte`、`sbyte`、`short`、`ushort`、`int`、`uint`、`long`、`ulong` | 整数输入，按实际类型转换和校验范围，默认 0。 |
| `float`、`double`、`decimal` | 数值输入，以 `.` 表示小数，拒绝无穷和 NaN，默认 0。 |
| `bool` | 复选框，默认 false。 |
| 枚举 | 下拉列表，使用枚举成员名称，默认使用第一个成员；不支持未定义值和组合 Flags。 |
| `int?`、`double?` 等可空数值 | 留空转换为 null；若设置 Required 则不能留空。 |
| `bool?`、可空枚举 | 转换允许空值。节点属性里的复选框和下拉框没有显式清空入口。 |

节点参数支持表中的类型。集合、复杂对象和日期等类型可以作为 Action 的普通属性使用。仅供运行使用的属性无需加 `[FlowParameter]`。

固定下拉选项用枚举定义。下拉框直接显示枚举成员名称，执行时 Action 收到对应的枚举值。

```csharp
public enum SamplingMode { Fast, Precise }

// 在 Action 类中声明参数属性。
[FlowParameter("采样模式", DefaultValue = SamplingMode.Fast, Order = 1)]
public SamplingMode AcquisitionMode { get; set; } = SamplingMode.Fast;
```

选项随流程配置变化时，属性用 `string` 保存稳定键，界面显示宿主给出的名称。例如「发送信号」的下拉列表由当前流程和工位提供，配置中保存目标信号的地址。

```csharp
[FlowParameter("目标信号", Required = true, OptionsSource = "flow.signals")]
public string Target { get; set; } = "";
```

`OptionsSource` 对应宿主已接入的来源。扩展动态下拉时，需要在编辑器接入选项提供者，并在执行前校验所保存的键。

C# 特性参数不能直接使用 decimal 常量；decimal 默认值可以写 `DefaultValue = "1.25"`，属性初始化写 `= 1.25m`。枚举默认值使用 `DefaultValue = FlowLogLevel.Information`。对必填字符串可使用空默认值，允许先保存草稿，补齐后再执行。

### 参数保存与执行

节点按 **C# 属性名** 保存参数键，值保存为文本。输入时校验并显示错误。内置模式执行前将参数转换成声明类型，创建 Action 实例并调用属性 setter，最后调用 `ExecuteAsync`。参数 setter 中只做赋值，设备操作放在 `ExecuteAsync` 中。

类特性的 ID 和属性名是配置兼容约定。修改已发布的 ID 或属性名需要自行迁移配置；修改显示名称、标题、说明或图标不需要迁移。缺失 Action 会保留节点并阻止执行，重复 ID 会报告冲突。

支持依赖注入的 Action 可以声明带服务参数的公开构造函数。在应用 Prism 容器注册这些服务，并在构建流程时用 `type => (IFlowAction)container.Resolve(type)` 创建 Action。Action 类型由目录自动按瞬态注册，每次执行使用独立实例；不要把运行中的可变节点状态放进共享单例。扫描过程不会调用构造函数。

脚本模式下不会创建原 Action，也不会调用它的 setter 或 `ExecuteAsync`；参数仍经过同样的类型转换，放入只读字典 `Parameters`。例如本例中的 `Count` 是 `int`，`Enabled` 是 `bool`，`Level` 是 `FlowLogLevel`，`Value` 为空时为 null。脚本可写：

```csharp
var count = (int)Parameters["Count"]!;
var value = (double?)Parameters["Value"];
Context.Log($"次数：{count}，附加数值：{value}");
```

## C# 脚本

支持脚本的节点可以选择 **内置逻辑** 或 **C# 脚本**，默认内置逻辑。选择脚本后不创建、不执行原 Action。切换执行方式保留参数和脚本文本。

```csharp
await Context.WaitIfPausedAsync(CancellationToken);
await Task.Delay(100, CancellationToken);
Context.Log((string)Parameters["Message"]!);
// Context.GetData<MyData>() 读取本次物料的业务数据。
// Context.GetStationSettings<MySettings>() 读取本次工位的配置。
```

- `Context`：`IProcessContext`，提供业务数据、工位/公共配置、日志和暂停协作。
- `Parameters`：按参数元数据转换后的只读字典，例如整数属性是 `int`，枚举属性是该枚举类型。
- `CancellationToken`：当前流程的终止令牌，异步等待和长循环应主动响应。
- `Hardware`：注入的 `IStationHardware`，通过 `AcquireAsync` 申请当前工位的源表／光谱仪。脚本使用 `using (...) { ... }` 释放使用权，详见 [设备开发指南](../docs/工位设备与流程开发指南.md)。

脚本编辑使用 `FlowScriptEditorView`（UserControl），通过 HandyControl `Dialog.Show(..., "HomePage")` 显示在应用内部，标题栏、背景及编辑器跟随应用主题。可拖动右下角调整大小，或点击标题栏按钮最大化／还原编辑区域。

脚本可引用注册的 Action 程序集中的公开类型，使用完整类型名或 `using`。`检查` 仅编译，不执行；返回错误行列并在编辑器标记。`应用` 将当前文本写回指定工位节点（允许保存语法未完成的草稿），`取消`/关闭弹层不会写回。随后仍需点击工位页面的“保存”。

Monaco 提供 C# 高亮、折叠、查找替换、上下文提示及 Roslyn 错误位置，不包含完整 C# 语言服务器。脚本在宿主进程内执行，适用于可信的本机流程配置，不是隔离沙箱；停止采用协作取消，不能强制终止不响应令牌的死循环。

## 转换为现有引擎流程

`BarChip.Flow` 不依赖 WPF 或 Prism。`FlowDefinitionBuilder.BuildStation` 接收图配置和 Action 工厂，生成 `StationDefinition`。生产由宿主捕获计划快照，`OperationExecutionService.PrepareStation` 为每个工位准备一次点计划和判定规则。`CreateRunner` 读取 `OperationRunData` 中已准备好的工位计划，构建本根 Bar 的执行器。

```csharp
using BarChip.Common.Serialization;
using BarChip.Flow.Operation;
using BarChip.Flow.Runtime;
using FlowEngine;

// 在 UI 线程上捕获配置。每次物料执行重新构建，工厂使用瞬态 Action 注册。
var services = container.Resolve<FlowRuntimeServices>();
var definition = new ProcessDefinition("产品流程");
foreach (var station in appContext.Condition!.StationConditions)
{
    var snapshot = ConfigurationSnapshot.Capture(station);
    definition.Add(services.Builder.BuildStation(snapshot.FlowConfiguration!,
        ((IOperationStationSettings)snapshot).StationName,
        services.CreateAction, snapshot));
}

// 公共配置和 MyData 也应由调用方按本次运行创建/快照。
var runner = new ProcessRunner<MyData>(definition);
var result = await runner.RunAsync(new MyData(), cancellationToken);
```

以上适配会在执行前校验，失败抛出 `FlowConfigurationException`，其 `Issues` 包含节点 ID。开始、结束的默认 Action、自定义 Action 或脚本都进入执行列表，坐标不影响执行顺序。原有 `.Add(action)` 编写方式、暂停、停止、日志和失败处理仍可直接使用。

## 编辑器依赖与离线发布

- Nodify 7.3.0：WPF 原生节点编辑。
- WebView2 SDK 1.0.4258.31：脚本窗口，目标机器需安装 Microsoft Edge WebView2 Runtime。
- Monaco 0.57.0：资源已经打包在 `BarChip.View/FlowEditorWeb/dist`，构建及发布自动复制，不从 CDN 加载。
- Roslyn C# Scripting 4.11.0：.NET 侧编译与执行。

普通 .NET 编译不需要 Node.js。修改前端资源后，在 `BarChip.View/FlowEditorWeb` 执行：

```text
pnpm install --frozen-lockfile
pnpm build
```

提交源文件、锁文件及更新后的 `dist`。`dist` 内保留 Monaco 许可证和打包器生成的许可声明。脚本窗口使用本地虚拟站点和 JSON 消息桥传递文本，不把用户 C# 拼接成 JavaScript。

## 构建与验证

```text
dotnet build BarChip.Flow/BarChip.Flow.csproj
dotnet build BarChip.App/BarChip.App.csproj
```

流程修改后，在开发环境中检查动作目录、图结构校验、脚本诊断、保存恢复及暂停和取消行为。界面修改同时检查画布、脚本窗口与深浅主题。

## 代码阅读与曲线数据

图形编辑由 `BarChip.View` 的 Nodify 页面完成；本项目保存纯流程配置并负责动作目录、参数校验、脚本及执行定义。`FlowValidator` 校验单路选择的有向无环图，允许分支与汇合，禁止循环和孤立节点。`FlowDefinitionBuilder` 创建全部节点动作，`FlowExecutionPlan` 运行时按出口选边，使用冻结快照。

动作通过 `OperationRunData` 提交曲线：Action 键决定图表来源，节点 ID、扫描序号和光谱点决定运行实例，`SourceKey` 匹配 Series。`RecordCurrentCurves` 替换整图，追加接口用于流式采样；共用 X 的多列数据应一次提交以保持通道一致。新增键无需增加专属图表控件。

完整原理见 [综合技术说明](../PROJECT_GUIDE.md)，曲线配置见 [图表接入](../BarChip.View/新增图表类型接入说明.md)。

## 声明式测量点执行

Action 通过 FlowAction.PointSource 声明逐点执行，生产执行器从 OperationRunData.PointPlan 取得点并设置 CurrentPoint。CurrentPoint.Configuration<T>() 返回独立条件副本，使用 RecordPoint(r => r.OsaPoints, new OsaPoint { ... }) 写入完整结果。RequiresCurve 独立控制曲线要求。新集合不增加执行器分支，详见 [从零接入测量集合](../BarChip.View/分档扩展与集合来源接入说明.md)。

运行计划由 `PointSourceCatalogue.Capture` 统一排序：来源中的点都继承 `ConditionBaseItem` 时，按配置的 `Index` 升序测试；同索引保持原集合顺序，没有索引约定的来源保持集合顺序。首页图表也使用这一计划，因此图表与实际测试顺序一致。排序不会改写原集合、`Index` 或 `PointId`；`MeasurementPoint.Position` 是排序后的连续执行位置，不能用它代替配置索引。光谱 Action 使用 `data.CurrentPoint.Configuration<CustomConditionItem>()` 读取该点的 `Index`、`Value` 和 `AddFunItem.AddMode`，并通过 `SingleConditionWithIth.IthEnable` 判断是否需要 Ith 修正。

快照是本次运行开始时实际测试条件的完整副本，保留派生类型和全部配置字段。下次启动时重新生成快照和顺序。LIV 的结果候选从冻结的工位流程生成，节点 ID 用于结果绑定，节点名用于显示。

每个 Chip 到达一个启用的 LIV 节点时扫描一次。多次采集时，在流程中放置多个 LIV 节点并手填各自的 `Index`。从 1 开始对应工位的 LIV 条件页签，`GetLivCondition(Index)` 返回该位置的扫描条件、计量点与偏置。曲线和结果按节点 ID 区分，`data.ScanNumber` 在 LIV 节点内为 `1`。

其它动作可声明 `ActionTimes` 节点参数表示扫描次数（1–5，默认为 1）。生产执行器先循环扫描，再遍历点位，每次调用 Action 只处理当前轮次和点位。运行图表键由 Action、节点、扫描序号和 PointId 共同决定。

每次调用前由执行器调用 `BeginMeasurement`，结束时调用 `EndMeasurement`，发布当前身份、采集顺序及完成、无数据、失败或中断状态。`CaptureCurveUpdate` 提供曲线与状态的一致快照，`Capture` 将状态保存到完成记录；Action 只提交数据，不操作界面跟随。

`LivScanAction` 通过 `RecordLivResult` 将当前节点的 Ith 写入 `LivResults`。`OsaScanAction` 通过 `RecordPoint` 写入中心波长、峰值功率和边模抑制比。通用写入器从运行计划复制点位身份，同一点再次写入时替换原值。测试记录、判定和导出共用这些结果，曲线用于图表。接入仪器后替换曲线采集和指标计算，并将动作能力改为 `Production`。

### 波长差计算

在采集规则所用点位的 OSA 节点之后加入「波长差计算」，读取差值的脚本排在该动作之后。`WavelengthDifferenceAction` 从本次工位快照读取规则，用两个点位的 `PointId` 查询当前 Chip 的 `OsaPoints`。它以被减点的中心波长减去减数点的中心波长，保留正负号，单位为 nm。

同一点多次采集时使用计算前最后写入的值。缺少任意一端的中心波长时，结果行的 `Delta` 为 `null`。中心波长相等时返回 `0`。每次执行按规则顺序替换列表，仅处理启用的规则。

```csharp
var data = Context.GetData<BarChip.Flow.Operation.OperationRunData>();
var differences = data.Result.WavelengthDifferences;
double? deltaNm = data.Result.GetWavelengthDifference("DCwl1");
```

`GetWavelengthDifference` 忽略规则名大小写与首尾空格。查不到规则或规则缺测时返回 `null`，可通过 `WavelengthDifferences` 是否包含对应条目区分。结果同时按规则 `PointId` 写入 `MeasurementData`，可在合格条件、分档、结果列表和 CSV 使用。停用的规则跳过计算，也不出现在当前工位的候选中。
