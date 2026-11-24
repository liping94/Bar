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
    Hardware --> Instrument[Instrument 仪表与档位]
    Hardware --> Spectrum[Spectrometer 光谱接口]
    Hardware --> Tcp[TcpCommunication 请求与响应]
    View --> Common[BarChip.Common 结果与判定模型]
    Flow --> Common
    View --> File[FileOperation 参数与CSV文件]
    App --> Data[BarChip.Data 数据库实现]
    Data --> DataContracts[BarChip.Data.Abstractions 数据契约]
```

图示为主要职责关系，完整编译依赖以各 `.csproj` 的 `ProjectReference` 为准。`WinApi` 保存 Windows API 生成配置。

生产逐颗执行由 `BarChip.Flow.Operation.OperationExecutionService` 承担，通过 `IOperationStationSettings` 消费宿主配置；View 的 `StationCondition` 实现该契约。`FlowRuntimeServices` 位于 Flow 的 `Runtime` 目录，Prism 注册位于 View 的 `Profiles`，WPF 图标位于 View 的 `Services/Flow`。各目录的职责与后续文件放置规则见 [目录职责与依赖约定](FILE_LAYOUT.md)。

## 一次生产运行的数据流

```mermaid
flowchart LR
    Model[型号与工位配置] --> Snapshot[捕获运行快照]
    Snapshot --> Validate[流程与设备引用校验]
    Validate --> Build[生成 StationDefinition]
    Build --> Runner[ProcessRunner 顺序执行]
    Runner --> Lease[按工位键申请设备租约]
    Lease --> Action[执行 Action 或脚本]
    Action --> Data[OperationRunData]
    Data --> Curves[曲线更新快照]
    Data --> Results[芯片结果快照]
    Curves --> UI[生产页图表与对比]
    Results --> Stats[SQLite 轮次存储、统计和历史查询]
```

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
    Editor[WPF 分组编辑器] --> Definition[CsvTemplateDefinition]
    Definition --> Compile[Compile 展开规则]
    Compile --> Template[CsvDocumentTemplate]
    Template --> Render[统一模板解析器]
    Public[公共对象与Chip行快照] --> Render
    Test[按工位和测量点匹配结果] --> Render
    Render --> Preview[完整文件预览]
    Render --> Export[CSV 原子写入]
```

模板保存来源关联和稳定键。预览与导出共用取值、格式及转义逻辑。生产任务启动时冻结型号模板，整根 Bar 完整成功后从数据库读取本轮结果导出；导出失败可在历史页独立重试。结果列表也保留固定格式导出入口。

## 配置和数据边界

| 内容 | 归属 |
| --- | --- |
| 测试计划、工位条件、流程 | `TestModelStore` 管理的 `<计划名称>.plan.json` 的 Condition 片段 |
| 工位曲线类型 | 同一计划文件的 StationPlots 片段 |
| CSV 文件模板 | 同一计划文件的 CsvTemplate 片段 |
| 设备连接和使用锁 | 硬件运行时，不放入 JSON 配置 |
| 运行日志、节点状态、曲线视口 | 当前运行或控件实例 |
| 用户、角色和权限 | LiteDB 权限库 |
| 测量结果持久化 | Flow 的 ProductionResultStore 逐颗事务提交到 SQLite，曲线单独保存 |

配置复制时重建稳定身份并重映射引用，编辑草稿与运行快照分离。新增能力应进入对应模块，避免把图表渲染、协议访问或数据库连接逻辑直接写进页面。
