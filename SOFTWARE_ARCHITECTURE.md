# BarChip 软件结构与运行链路

技术选型和实现细节见 [综合技术说明](PROJECT_GUIDE.md)，各项目入口与构建命令见 [README](README.md)。以下模块名称均对应当前解决方案。

## 模块关系

```mermaid
flowchart TB
    App[BarChip.App 应用组合入口] --> View[BarChip.View 界面与业务编排]
    App --> Permission[BarChip.PermissionControl 账号与权限]
    View --> Share[BarChip.Share 主题与共享控件]
    View --> Language[BarChip.Language 语言资源]
    View --> Flow[BarChip.Flow 流程配置与业务动作]
    Flow --> Engine[FlowEngine 执行引擎]
    View --> Hardware[BarChip.Hardware 连接与设备占用]
    Flow --> Contracts[BarChip.Hardware.Abstractions 设备契约]
    Hardware --> Contracts
    Contracts --> Instrument[Instrument 仪表与档位]
    Contracts --> Spectrum[Spectrometer 光谱接口]
    Contracts --> Switches[BarChip.Switches 开关接口]
    Contracts --> Tcp[TcpCommunication 运动控制请求与响应]
    Instrument --> HardwareCore[BarChip.Hardware.Core 仪表通信基础]
    Switches --> HardwareCore
    View --> Common[BarChip.Common 结果与判定模型]
    Flow --> Common
    View --> File[FileOperation 参数与CSV文件]
    App --> Data[BarChip.Data 数据库实现]
    Data --> DataContracts[BarChip.Data.Abstractions 数据契约]
```

图示为主要职责关系，完整编译依赖以各 `.csproj` 的 `ProjectReference` 为准。`WinApi` 保存 Windows API 生成配置。

生产逐颗执行由 `BarChip.Flow.Operation.OperationExecutionService` 承担，通过 `IOperationStationSettings` 消费宿主配置。Action 通过元数据属性（`SingleSuccessOutput`、`DeferredAfterBar`、`ResultPointSourceId`、`SingleScanOnly`）与扩展契约（`IStationFlowNodeValidator`、`IDeferredBarAction`、`FlowActionMetadataIndex`）接入预检、整 Bar 后处理和结果点识别。View 的 `StationCondition` 实现 `IOperationStationSettings` 契约，生产调度与信号协作由 `BarChip.View.Services.Operation.ProductionRunCoordinator` 统一管理。`INotificationService`（`GrowlNotificationService`）统一承载 `HomePage` Growl 通知与确认。Flow 在 `Metadata/FlowActionIcon.cs` 提供图标数据，View 在 `ViewModels/Flow/FlowActionIconSource.cs` 负责 WPF 转换。`FlowRuntimeServices` 位于 Flow 的 `Runtime`，Prism 注册位于 View 的 `Profiles`。各目录的职责见[目录职责与依赖约定](FILE_LAYOUT.md)。

## 一次生产运行的数据流

```mermaid
flowchart LR
    Model[型号与工位配置] --> Snapshot[捕获运行快照]
    Snapshot --> Plan[PrepareStation 准备工位点位和规则]
    Plan --> Preflight[总流程预检放行]
    Preflight --> Build[每根 Bar 创建 OperationRunData 和运行器]
    Build --> Runner[ProcessRunner 顺序执行]
    Runner --> Action[执行 Action 或脚本]
    Action --> Lease[按需申请设备租约]
    Action --> Data[测量结果与曲线]
    Data --> Curves[曲线更新快照]
    Data --> Results[逐颗评价并捕获结果]
    Curves --> UI[生产页图表与对比]
    Results --> Stats[SQLite 轮次、逐工位结果与良率]
    Stats --> Report[完整 Bar 按流程请求生成 CSV]
```

同一生产任务的各根 Bar 复用工位快照、点计划和规则。`OperationRunData.Settings` 读取冻结的工位条件，硬件租约读取同一快照中的设备绑定。脚本可用 `Run.Settings`、`Run.CurrentPoint`、`Run.Result` 和 `AcquireDevicesAsync` 访问当前执行所需的数据和设备。详见 [运行参数接入说明](BarChip.Flow/运行参数接入说明.md)。

流程图支持条件、异常分支和汇合，执行时选择一条路线；画布位置不决定顺序。禁用节点统一跳过。暂停与停止由动作协作响应。设备租约在使用结束时释放，不依赖结束节点必然执行。

## 曲线的两级配置与实例身份

```mermaid
flowchart LR
    Station[工位独立曲线库] --> Type[PlotTypeDefinition]
    Type --> ActionKeys[ActionIds 来源动作键]
    Type --> Axes[轴定义与轴ID]
    Type --> Series[Series 样式与 SourceKey]
    FlowNode[流程节点ID与扫描次数] --> Identity[运行图表键]
    ActionKeys --> Identity
    Point[光谱点ID] --> Identity
    Identity --> Instance[独立图表实例]
    Values[采集数据的 SourceKey 与 X/Y] --> Instance
    Series --> Instance
    Axes --> Instance
```

Action 目录键匹配图表类型，`SourceKey` 匹配曲线通道，运行图表键区分节点、扫描和测量点。这三种身份不能互相替代。

## CSV 模板编译链路

```mermaid
flowchart LR
    Editor[WPF CSV 模板工作台] --> Definition[CsvTemplateDefinition]
    Definition --> Compile[Compile 解析字段与表头]
    Compile --> Template[CsvDocumentTemplate]
    Template --> Render[统一模板解析器]
    Public[公共对象与Chip行快照] --> Render
    Test[工位条件与测量点结果] --> Render
    Render --> Preview[完整文件预览]
    Render --> Export[CSV 原子写入]
```

模板保存每列的字段身份和表头规则。预览与导出共用取值、格式及转义逻辑。生产任务启动时按冻结的工位参数生成表头，整根 Bar 完整成功后使用本轮 Chip 结果导出。结果列表也保留固定格式导出入口。

`[DataField]` 声明公共信息、工位条件和实测属性的字段 ID、显示名称、单位和可选 CSV 表头。实测属性的同一声明供生产结果列使用，数值默认也进入合格和分档候选。逐点结果通过 `[ResultCollection]`、`[PointSource]` 和 `PointId` 关联配置点。新增字段的代码示例见 [分档、合格性与 CSV 字段接入](manual/编程手册/09-分档合格与CSV字段接入.md)。

## 配置和数据边界

| 内容 | 归属 |
| --- | --- |
| 测试计划、工位条件、流程 | `TestModelStore` 管理的 `<计划名称>.plan.json` 的 Condition 片段 |
| 工位曲线类型 | 同一计划文件的 StationPlots 片段 |
| CSV 文件模板 | 同一计划文件的 CsvTemplate 片段 |
| 设备连接和使用锁 | 硬件运行时，不放入 JSON 配置 |
| 运行日志、节点状态、曲线视口 | 当前运行或控件实例 |
| 用户、角色和权限 | LiteDB 权限库 |
| 测量结果持久化 | `ProductionResultStore` 保存 `BarTestRuns` 和 `TestResult`（含 `GradeDetails` 结构化分档明细），后者每颗 Chip 每个工位分别提交，并支持按保留天数分批清理过期记录 |
| 原始曲线 | `OperationRunData` 保存当前 Chip 的曲线，生产页 `OperationRoundCurveStore` 在内存中保留当轮各 Bar/Chip 曲线供点击芯片回看，新一轮开始时按作用域清理；图片按业务流程或界面导出 |

配置复制时重建稳定身份并重映射引用，编辑草稿与运行快照分离。工位测试条件通过 `IConditionValidatable` 与 `StationTestSettings.ValidateConditions()` 统一校验；对象复制使用显式 `Clone`/`CopyFrom` 与 `DataSnapshot`。新增能力应进入对应模块，避免把图表渲染、协议访问或数据库连接逻辑直接写进页面。
