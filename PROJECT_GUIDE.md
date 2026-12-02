# BarChip 综合技术说明

从 [19 个项目的入口](#3-模块分层与启动) 可以定位代码。新增业务先看[结果字段和测量点](#10-新增字段与测量点)、[新增-action](#11-新增-action-并接入曲线)、[运行参数、设备和图片](#12-action-读取参数申请设备和保存图片)。日常构建入口见 [README](README.md)，模块关系见 [软件结构图](SOFTWARE_ARCHITECTURE.md)。

## 1. 项目解决什么问题

BarChip（界面名称 PSS BAR）是面向 Bar 芯片测试的 Windows 桌面软件。配置以“测试计划 → 工位 → 测试条件与流程”组织；生产界面按料盒、Bar、Chip 展示任务、结果和曲线。硬件目录集中维护设备，工位通过稳定键引用设备，动作从运行上下文取得配置和设备访问权。

`LivScanAction` 生成 `voltage`、`po`、`im`、`se`、`rd` 五路演示曲线，`OsaScanAction` 逐点生成 `intensity` 曲线及光谱点指标，`IrVrAction` 流式写入 `reverseCurrent`。三者均使用模拟采样。用这些动作做验证时，在测试操作页勾选「记录为模拟」，再从生产统计的「模拟数据」中查询。EA、运控和原始数据导出目前为占位动作，启用后会在运行校验中被拒绝。MES 动作目前也标为演示。

## 2. 技术框架及其用途

| 技术 | 当前版本或目标 | 在项目中的用途 |
| --- | --- | --- |
| .NET / WPF | 应用与界面 `net6.0-windows`，多数服务 `net6.0` | Windows 桌面界面、绑定、模板、Dispatcher |
| .NET Standard | `FlowEngine`、`TcpCommunication` 为 `netstandard2.0` | 避免通用流程和通讯依赖 WPF |
| Prism / DryIoc | 8.1.97 | 依赖注入、区域导航、按需模块、对话框 |
| CommunityToolkit.Mvvm | 8.4.2 | 命令生成等 MVVM 支持；通知基类同时使用 Prism |
| HandyControl | 3.5.1 | 桌面输入、窗口和常用控件 |
| ScottPlot.WPF | 5.0.55 | 多坐标轴曲线、数据更新、缩放和对比 |
| Nodify | 7.3.0 | 原生 WPF 流程节点、端口、连线与画布交互 |
| WebView2 + Monaco | 1.0.4258.31 / 0.57.0 | C# 脚本编辑窗口；流程画布本身使用 Nodify |
| Roslyn Scripting | 4.11.0 | C# 脚本诊断、编译及进程内执行 |
| Newtonsoft.Json | 各项目 13.0.x | 参数、型号、模板序列化及派生类型恢复 |
| SqlSugar / LiteDB | 5.1.4.221 / 5.0.21 | 统一数据库接口，以及账号权限存储 |
| Serilog | 见 `Directory.Packages.props` 和 `BarChip.App/log.json` | 应用日志、结构化生产诊断和日志查询 |
| AutoMapper | 16.2.0 | 对象映射配置 |
| System.Threading.Channels | 8.0.0 | TCP 请求队列和顺序消费 |
| NI VISA / CsWin32 | 仓库引用的 NI 程序集 / 0.3.321 | 仪器访问和 Windows API 声明生成 |

CSV 写入由 `FileOperation.Csv` 自行实现转义、格式化和文件写入，当前项目没有 CsvHelper 包引用。主程序为 Windows x64；NI 驱动需匹配位数。使用与 VS 2022 共用的 SDK 9.0.317 及现有预览语法，包版本集中管理。

## 3. 模块分层与启动

`BarChip.App` 是组合入口：读取日志配置，注册映射、数据库工厂、主题、硬件运行时、权限服务和导航模块。`BarChip.View` 负责业务编排及界面；`BarChip.Flow` 将配置转换为业务动作；`FlowEngine` 只关心执行顺序、上下文、暂停、取消和日志。

`BarChip.Hardware.Abstractions` 声明设备绑定和租约，`BarChip.Hardware` 管理连接、型号发现、驱动和占用。`BarChip.Hardware.Core` 提供型号特性及 TCP、COM 通信，`Instrument` 和 `BarChip.Switches` 分别实现源表和开关能力。光谱及运动控制由 `Spectrometer` 和 `TcpCommunication` 提供。配置通过 `FileOperation` 保存，数据库操作通过 `BarChip.Data.Abstractions` / `BarChip.Data` 提供。

主导航和测试条件页面由 `BarChip.View/Profiles/NavigationModules.cs` 等按需模块注册。菜单配置位于 `BarChip.View/Settings/menus.json`。`code` 用于授权，`viewName` 用于 Prism 导航。登录成功后显示首页，重型参数和设备加载由相应服务初始化。

| 项目 | 职责和源码入口 |
| --- | --- |
| [BarChip.App](BarChip.App/README.md) | `App.xaml.cs` 组合容器、登录、日志、全局资源和关闭顺序。 |
| [BarChip.View](BarChip.View/README.md) | `Profiles` 注册页面，`Store` 管理计划，`ViewModels` 编排生产、条件、模板、设备和日志。 |
| [BarChip.Common](BarChip.Common/README.md) | `StationTestSettings`、`ResultItem`、点位目录、规则计划和字段元数据。 |
| [BarChip.Flow](BarChip.Flow/README.md) | `ActionCatalog` 发现动作，`FlowRuntimeServices` 组合流程，`OperationExecutionService` 逐颗执行，`ProductionResultStore` 保存生产数据。 |
| [FlowEngine](FlowEngine/README.md) | `ProcessRunner`、`IProcessContext`、流程状态、日志、暂停和取消。 |
| [BarChip.Hardware.Abstractions](BarChip.Hardware.Abstractions/README.md) | `StationDeviceBinding`、设备租约、驱动工厂和温度校准契约。 |
| [BarChip.Hardware](BarChip.Hardware/README.md) | `HardwareModelCatalog` 发现型号，`HardwareDriverRegistry` 创建驱动，`HardwareRuntimeService` 管理会话和占用。 |
| [BarChip.Hardware.Core](BarChip.Hardware.Core/README.md) | 共用的 TCP/串口、`ICommunication`、`InstrumentBase` 和 `HardwareModelAttribute`。 |
| [Instrument](Instrument/README.md) | 源表及 DMM 协议、VISA、`ISmuChannel`、量程能力及单位换算。 |
| [BarChip.Switches](BarChip.Switches/开关设备接入与使用.md) | `IOpticalSwitch` 和 `IElectricalSwitch`，供具体厂商驱动与工位绑定使用。 |
| [Spectrometer](Spectrometer/README.md) | `ISpectrometer`、`SpectrometerBase` 和光谱数据接口。 |
| [TcpCommunication](TcpCommunication/README.md) | `TcpCommunicationClient` 实现运动控制等场景的有序请求、帧和响应。 |
| [BarChip.Data.Abstractions](BarChip.Data.Abstractions/README.md) | `IDatabaseServiceFactory`、`IDataService`、查询、仓储和存储标记。 |
| [BarChip.Data](BarChip.Data/README.md) | SQLite、SQL Server、Oracle 和 LiteDB 的具体实现及实体映射。 |
| [FileOperation](FileOperation/README.md) | `LocalStorage`、`IniFile` 和通用 CSV 解析、渲染及文件写入。 |
| [BarChip.PermissionControl](BarChip.PermissionControl/README.md) | 认证、角色、授权、LiteDB 权限存储及用户与角色页面。 |
| [BarChip.Share](BarChip.Share/README.md) | 主题、资源字典、共享控件和交互行为。 |
| [BarChip.Language](BarChip.Language/README.md) | `LangService` 和中英文资源，支持运行时切换。 |
| [WinApi](WinApi/README.md) | CsWin32 将 `NativeMethods.txt` 的 API 清单生成供调用方使用的签名。 |

## 4. 型号、工位与草稿为什么能够隔离

主要入口是 `Store/TestModelStore.cs`、`Store/TestPlanFile.cs` 和 `Store/AppContext.cs`。默认目录为 `%LOCALAPPDATA%/Pss/Storage/TestPlans`：

```text
TestPlans/
  .active                  上次成功启用的文件名
  <计划名称>.plan.json      参数、工位、流程、工位曲线库和 CSV 模板
```

计划列表仅枚举文件名，不读取计划内容；选中查看、作为复制来源或启用时才加载相应文件。启动仅读取当前计划。名称决定文件定位和列表身份，编码只作为计划元数据。旧索引和多文件结构不迁移。

`TestPlanFile` 让参数、图表及模板共用同一路径的锁，分别更新 Condition、StationPlots、CsvTemplate 片段；先写临时文件再原子替换，其它片段保留。

编辑器维护草稿和保存基线。`IModelDraft` 参与统一保存与计划切换，`IModelDraftCheckpoint` 在切换失败时恢复草稿。工位曲线页按工位缓存编辑器状态。复制重建工位 GUID 并映射曲线库、模板和信号引用，测量点 GUID 保留。各模块保存分别原子替换文件，整批草稿保存不作为一个事务。

## 5. 曲线配置及曲线与来源的关联

### 5.1 三类标识解决不同问题

| 标识 | 示例 | 作用 |
| --- | --- | --- |
| Action 目录键 | `builtin.liv` | 声明哪种动作是图表来源；存于 `PlotTypeDefinition.ActionIds` |
| 运行图表键 | 由 `OperationChartIdentity.Create` 生成 | 区分动作节点、扫描次数及光谱点；生产界面还按工位组织图表 |
| Series 数据键 | `voltage`、`po` | 把一列 Y 值与对应曲线样式关联；存于 `PlotSeriesDefinition.SourceKey` |

Action 键不等于 Series 键。同一个 Action 节点可以重复扫描；同种 Action 也可以放入多个流程节点。节点 GUID 和扫描序号使这些图表各自保留数据。光谱动作再用 `PointId` 区分测量点。

### 5.2 配置怎样变成图表

`Models/PlotTypeConfiguration.cs` 定义三层数据：

- `PlotAxisDefinition`：轴 ID、方向、位置、标题、颜色、范围、刻度和网格。
- `PlotSeriesDefinition`：Series ID、数据键、X/Y 轴 ID、颜色、线型、线宽、标记及可见性。
- `PlotTypeDefinition`：图表标题、图例、轴与 Series 集合、Action 关联、对比开关及修订号。

`PlotConfigurationRules` 验证 ID、颜色、有限数值、范围和轴引用；`ValidateChartBindings` 阻止同一工位库里的一个 Action 来源同时关联到多个类型。`CurvilinearViewModel` 编辑这些纯配置，`PlotTypeConfigurationService` 保存和发布变更，`AppContext.GetPlotTypes(stationId)` 提供工位独立服务。

`OperationChartInstances.Create` 遍历工位流程中的动作节点，按 Action 键查找曲线类型，结合扫描次数、光谱点创建图表视图模型。运行时的轴对象、数据数组和缩放视口属于各图表实例，配置快照只共享参数含义。

### 5.3 采集数据怎样找到对应曲线

运行器设置 `OperationRunData` 中的当前 Action、节点、扫描次数及测量点。动作使用统一接口提交数据：

```csharp
var data = context.GetData<OperationRunData>();
data.RecordCurrentCurves(current, new OperationCurveChannel[]
{
    new("voltage", voltage),
    new("po", power)
});
```

示例中的三个数组应来自同一批采样且长度一致。`current` 是共用 X；每列 Y 用自己的 `SourceKey` 标识。编辑器中对应 Series 的 `SourceKey` 必须写成 `voltage` 或 `po`，然后分别关联电压轴、功率轴。修改显示名称或轴顺序不影响数据匹配。

流式采集可以使用 `AppendCurrentCurvePoint` / `AppendCurrentCurvePoints`，完整结果使用 `RecordCurrentCurves`。`OperationPlot` 合并刷新请求，在 UI 线程绘制；`ConfiguredPlotRenderer` 根据轴 ID 建立坐标轴，并按来源键配置 Series。不可见图表通过视口检查减少无效绘制。对比及放大窗口使用各自的数据和配置快照。

排查“有来源但没有曲线”时，依次检查：工位流程是否存在对应节点、Action 键是否关联类型、采集是否提交数据、`SourceKey` 是否一致、Series 是否可见、轴 ID 与范围是否有效。完整扩展步骤见 [新增图表类型接入说明](BarChip.View/新增图表类型接入说明.md)。

## 6. 源表型号、档位和条件引用

源表配置的“来源”与曲线数据来源属于不同机制。`BarChip.Hardware/HardwareModelCatalog.cs` 通过型号元数据发现源表和开关驱动。`Instrument/Models/SourceRanges.cs` 定义电流、电压、光功率、背光等角色的能力档位和用户配置。新增光开关或电开关型号见[开关设备接入与使用](BarChip.Switches/开关设备接入与使用.md)。

具体源表在构造函数中直接创建通道，通道保存名称和协议地址，`ChannelCount` 就是实际通道数量；支持模式和参数限制由具体通道在配置时直接校验。PSS 尚未接入通道，返回的 0 只表示驱动实现数量。源表原始命令直接使用 `Execute / Query / Read`，通道通过 `SmuConfiguration` 选择直流/脉冲和固定/扫描，再执行 `Configure / Start / ReadResult / Stop`。字节传输留在 `ICommunication`，完整响应和超时归 `InstrumentBase`；故障会话必须新建，不能继续收取迟到响应。实现和扩展方法见 [Instrument](Instrument/README.md)。

目录只读取型号特性并校验构造入口以自动注册，不创建仪器，也不需要静态规格对象。硬件页的档位候选、版本和校验独立保留。通道状态及共享资源由 `SourceMeter` 管理，多个固定直流通道可并存，脉冲或扫描独占整机。Keithley 的脚本格式集中在通道内，不再增加仪器继承层。

`UnitCatalog` 集中定义物理量、单位代码、显示符号及十进制换算系数。`InstrumentRange` 保存设备绑定键、型号、档位 ID、能力版本及精确值。相同物理量下不同单位表达的等值档位可以匹配，跨物理量换算会被拒绝。

设备修改通过 `SourceRangeReferenceService` 检查已保存型号中的引用。`SourceRangeSynchronizationService` 使用已经发布的硬件配置同步当前型号所有工位，不依赖用户是否打开条件页面。替换源表时按有效身份、等值档位和默认档等规则协调引用；不能把一个失效引用静默当作有效测量档位。运行前还会验证能力状态，待验证档位可以用于配置，但不能直接视为已具备真实执行能力。

## 7. 流程图的实现原理

### 7.1 图形只是配置的编辑界面

`FlowConfigurationView.xaml` 使用 Nodify，`FlowNodeViewModel`、端口和连接视图模型维护位置与交互。持久化对象为 `FlowConfiguration`、`FlowNode`、`FlowConnection`，保存节点 GUID、Action 键、参数文本、执行方式、脚本、连线和视口。

连线和节点结果决定执行路线，节点坐标不影响顺序。图保留一个开始、一个结束；普通节点以右侧蓝色出口继续、底部红色 ! 出口处理故障，条件节点用绿色 ✓ 和橙色 ✕ 选路，配合不同线型及悬停说明，每个出口最多一条线，输入允许汇合。执行时只选择一条路线，不并行分叉；禁止循环、自连和孤立节点。

### 7.2 元数据让动作可以扩展

`[FlowAction]` 声明动作键、显示名、说明、图标和脚本能力；`[FlowParameter]` 声明可编辑属性、默认值、顺序和范围。`ActionCatalog` 扫描已登记程序集，构造动作目录与参数描述。发现阶段不执行动作业务构造逻辑，重复目录键会产生诊断。

`FlowValidator` 检查图结构、出口、Action、参数和脚本。`FlowDefinitionBuilder` 创建节点动作与 `FlowExecutionPlan`，运行时根据 `FlowOutput` 选边，异常路线保留原始错误供 `Context.LastError` 读取。生产执行器先运行开始处理一次，再让每颗 Chip 沿图选路，最后执行结束处理一次。等待、发送与条件节点同样按每颗 Chip 执行，没有阶段配置。`FlowEngine.ProcessRunner` 执行图动作及独立结束处理，保持业务无关。

### 7.3 脚本、暂停和设备释放

脚本窗口使用 WebView2 加载本地 Monaco 资源，宿主与网页交换文本、版本和诊断。Roslyn 编译只做诊断，实际执行由运行服务发起；脚本模式替代当前节点的原生 Action。脚本可以访问 `Context`、`Parameters`、硬件服务和取消令牌，属于进程内可信代码扩展。

试运行先捕获工位和公共配置快照，之后的编辑不会改变正在运行的配置。暂停和停止采用协作方式：动作循环检查取消令牌，并在合适位置调用 `WaitIfPausedAsync`。同步设备 I/O 或忽略令牌的脚本不会被强行终止。

`IStationHardware.AcquireAsync` 按稳定绑定键申请设备，返回 `IStationDevicesLease`。同一设备的占用受到运行时锁保护；多设备通过一次租约共同申请，并在 `using` / `finally` 中释放。正常完成和 `Context.EndFlow(reason)` 提前结束会执行结束处理一次；失败、停止不执行，资源清理不能依赖结束节点。

工位协作通过等待/发送信号节点配置，地址为目标工位 ID 和信号名称。一次发送提供一次许可，先发后等有效，同名信号不跨工位广播。同一型号、料盒共享会话，故障和停止使相关组失效，工位停止后“重置协作”；试运行有独立会话及手动发信号入口。提前结束返回 `EndedEarly`，不补记未完成 Chip。配置示例及运行边界见 [工位协作与分支流程](BarChip.Flow/工位协作与分支流程.md)。

新增动作和实际硬件接入见 [业务流程说明](BarChip.Flow/README.md)、[硬件层说明](BarChip.Hardware/README.md)。

## 8. CSV 模板配置的实现原理

从「计划配置 → CSV 模板」打开原生 WPF 工作台。界面按 [CSV 模板原型](BarChip.View/Prototype/CsvTemplate/index.html) 布局。

### 8.1 编辑规则与输出模板分离

`CsvTemplateDefinition` 版本 7 依序保存每列的字段选择、基础列名、工位前缀和测点条件开关、拼接顺序、连接符和数字格式，并保存分隔符及文件开头。`Compile` 生成 `FileOperation.Csv.CsvDocumentTemplate`，其中 `PreambleRows` 是文件级说明，`Columns` 是逐颗 Chip 的数据列。

计划文件的 `CsvTemplate` 片段保存设计状态与编译后的列。字段通过工位 ID、点位 ID 和指标 ID 绑定，当前元数据提供实际读取的属性路径。工位前缀和测试条件按参与本次任务的工位配置刷新。

左侧字段库支持搜索、分类筛选及拖放绑定。中间用表头和取值两行编辑模板，下方查看表格或 CSV 文本。右侧配置选中列的格式和输出选项。预览使用当前型号字段生成的模拟轮次。

### 8.2 字段如何取值

| 来源 | 值来自哪里 | 示例用途 |
| --- | --- | --- |
| `Literal` | 模板固定文本和冻结的工位设定 | 报告说明、温控、LIV 扫描、测点设定 |
| `Document` | 当前文件级公共快照 | Bar 编号、历史测试人员与时间 |
| `Common` | 当前 Chip 数据行 | 芯片号、槽位号、逐行计算字段 |
| `Test` | 当前行中匹配工位键的结果对象 | LIV 节点的 Ith、光谱点指标 |

CSV 模板统一发现 `[CsvTemplateField]` 标注的文件信息、Chip 信息、工位和测点条件以及测试结果。`Name`、`DisplayName`、`Unit`、`Id` 分别提供默认列名、字段库说明、单位和稳定字段身份。`[Grade]` 负责合格判定和分档。CSV 编辑器从 `StationTestSettings` 当前配置和已注册的测点读取条件，生产导出使用任务启动时的工位配置快照。字段键保存稳定身份，编译时解析实际属性路径。测量集合按来源 ID 和 `PointId` 定位结果项。扩展步骤见 [模板字段与数据填充](BarChip.View/模板字段与数据填充说明.md)。

`CsvFileInfo` 由业务提供文件信息。`CsvChipRecord` 每条代表一颗 Chip，包含 `CsvChipInfo` 和若干 `CsvStationResult(StationId, ResultItem)`。`BarChip.Flow.Export.CsvReportData` 复制公共属性和各工位结果，转换成 FileOperation 的导出输入。Action 使用当前任务传入的模板与数据。详细来源及赋值方法见 [模板字段与数据填充](BarChip.View/模板字段与数据填充说明.md)。

### 8.3 预览、导出和当前接入范围

`PreviewDocument` 与 `ExportDocumentAsync` 经过同一解析逻辑，统一处理空值、数字/日期格式、CSV 引号和换行转义。导出先写临时文件，再替换目标文件。每次文档导出生成完整文件；旧 `ICsvExport` 的追加模式是另一套接口。

生产任务开始时冻结模板和参与工位的条件。流程实际经过 `CsvExportAction` 时登记导出请求，整根 Bar 测试和结束处理成功后，用本次的 Chip 记录导出一次。依次模式将参与工位放在同一颗 Chip 的数据行，独立模式中其余工位的值留空。按「系统配置 → 数据存储」保存的本机路径写入报告，启用服务器路径时再复制一份。

生产页手动 `OperationViewModel.Export` 仍调用 `CreateCsv` / `OperationExportService.Save` 输出固定结果列表。正式报告的数据生命周期、构造函数注入与字段赋值见 [模板字段与数据填充](BarChip.View/模板字段与数据填充说明.md)，通用接口见 [CSV 文件模板](FileOperation/Csv/DOCUMENT_TEMPLATE.md)。

## 9. 合格判定、分档与结果保存

`BarInfo`、`ChipInfo` 组织实物身份。`BarTestRun` 保存本轮计划与状态，`ResultItem` 保存当前工位一颗 Chip 的结果和产品信息快照。`ChipTestSummary` 是扩展模型，生产库只创建 `BarTestRuns` 和 `TestResult`。`OsaPoint.PointId` 将结果与配置点关联。`IResultEvaluationSettings` 从工位配置生成规则计划，业务通过 `EvaluateQualification` / `EvaluateGrades` 使用。详细约束见[测试数据模型说明](BarChip.Common/测试数据模型说明.md)。

合格范围为闭区间 `[Min, Max]`，分档区间为左闭右开 `[Min, Max)`。缺失点、重复点、空值或非有限数值不能当作零；空合格计划不产生“自动合格”结论。分档匹配、未匹配、冲突与无效结果分别保留状态，分档本身不替业务决定整颗 Chip 的最终结论。批量数据需要同一规则时，先创建计划，再复用接收计划的重载。

`Snapshot` 保留结果身份并隔离可变数据。每颗 Chip 在每个工位跑完后，执行器等待 `ProductionResultStore.CommitAsync` 成功再继续。第三工位中断时，前两个工位已经提交的结果仍能用同一 `TestRunId` 和 `ChipId` 找到。保存值包含 `Passed`、`Rank` 及测量数值，原始曲线和逐项判定用于运行状态。良率从这两张表计算，优先选择最新完整轮次，部分复测不覆盖上次完整轮次。参见[生产运行与追溯及 SQL 查询示例](BarChip.Flow/生产运行与追溯.md#查询一颗-chip-的工位记录)。

## 10. 新增字段与测量点

### 10.1 先确定字段属于哪里

| 需要表达的信息 | 放置位置 | 声明方式 |
| --- | --- | --- |
| 每颗 Chip 在一个工位只产生一个数值 | `ResultItem` | `[Grade]` 进入两种规则目录，`[CsvTemplateField]` 进入模板字段库，可同时使用 |
| 每个光谱点或 Vf 点都有同一指标 | `OsaPoint` 或 `VfPoint` | 在点 DTO 上加属性，沿用现有来源和点身份 |
| 新的点位类别，每个点独立产生测量结果 | `StationTestSettings` 的点来源、`ResultItem` 的集合、独立点 DTO | 配置声明 `[PointSource]`，结果集合及数值成员声明 `[Grade]`，导出成员声明 `[CsvTemplateField]` |
| 扫描起点、偏置或其他工位设定值 | `StationTestSettings` 下实际条件类 | `[CsvTemplateField]` 进入模板条件，编辑控件绑定同一条件属性 |
| 报告公共信息或逐行公共值 | `CsvFileInfo` 或 `CsvChipInfo` | `[CsvTemplateField]` 提供目录，报告调用方给实际对象赋值 |

### 10.2 增加一个工位单值

在 [ResultItem.cs](BarChip.Common/Models/ResultItem.cs) 加入以下属性。示例新增「暗电流」，`Ith` 是仓库里已接入的同类字段。

```csharp
/// <summary>当前 Chip 的暗电流，单位为 μA。</summary>
[Grade("暗电流", Id = "dark-current", Unit = "μA")]
[CsvTemplateField("Idark", Id = "dark-current", DisplayName = "暗电流", Unit = "μA")]
public double? DarkCurrentMicroamps { get; set; }
```

在采集动作中写入 `data.Result.DarkCurrentMicroamps = measuredAmps * 1_000_000d;`，其中 `measuredAmps` 来自测量结果。用有限数值表示实测值，用 `null` 表示缺测，`0d` 表示实测为零。按允许的真实单位给范围设限。把计算排在显式判定节点前，生产执行器也会在本颗 Chip 提交前执行自动判定。

重启后，在当前工位的「参数分档」和「合格性判断」展开左侧「单值属性」分组，选择「暗电流」，再分别配置分档区间和合格范围。在「模板配置」选择同工位的测试结果字段并拖入数据列。属性声明提供候选项，规则和报告列由用户选定并保存。`Rank`、`NgCode` 等文本同样可加到 CSV，它们属于报告字段。

这个公共读写标量会映射为 `TestResult` 的新列。新库按模型建表，已有 SQLite 库由 `EnsureEntityAsync` 校验字段，需要显式添加列。以下示例对应上面的可空数值属性，应先对开发库或实际库的备份验证。

```sql
ALTER TABLE TestResult ADD COLUMN DarkCurrentMicroamps REAL NULL;
```

### 10.3 给现有光谱点增加子项

把下面成员加到 [ResultItem.cs](BarChip.Common/Models/ResultItem.cs) 的 `OsaPoint`，并在 `OsaScanAction` 现有的 `new OsaPoint { ... }` 中给 `WidthNm` 赋实际分析值。若在演示采集验证目录和报告，可使用同一模拟器的 `simulator.WidthNm`。

```csharp
[Grade("半高宽", Id = "width", Unit = "nm")]
[CsvTemplateField("Fwhm", Id = "width", DisplayName = "半高宽", Unit = "nm")]
public double? WidthNm { get; set; }
```

工位先保存至少一个光谱点。规则目录显示「光谱点 → 实际配置点名 → 半高宽」，模板为每个配置点生成对应的测试结果字段。现有写入仍为 `data.RecordPoint(r => r.OsaPoints, result)`。`PointResultWriter` 复制 DTO、填入当前计划点的 `PointId`，同点再次写入会替换整条结果。点数据随 `MeasurementData` JSON 保存，新子项无需加 SQL 列。重命名或重排配置点保留原绑定，重新创建点会产生新 ID。

### 10.4 新增一套点集合

下面以计量工作台已经有的 `DataType.Po` 为例。按三个位置分别加入声明。

1. 在 `BarChip.Common/Models/PoPoint.cs` 定义结果点。

   ```csharp
   namespace BarChip.Common.Models;

   public sealed class PoPoint : ResultPointBase
   {
       public const string SourceId = "po";

       [Grade("前光功率", Id = "power", Unit = "mW")]
       [CsvTemplateField("Po", Id = "power", DisplayName = "前光功率", Unit = "mW")]
       public double? PowerMilliwatts { get; set; }
   }
   ```

2. 给 `StationTestSettings.MeteringCondition` 增加 `[PointSource(PoPoint.SourceId, DataType.Po)]`，保留已有的 Vf 来源声明。在计量工作台填写当前工位的 Po 点。
3. 给 `ResultItem` 增加集合，沿用结果文件已有的映射和 JSON 命名空间。

   ```csharp
   [Grade("前光功率点", Id = PoPoint.SourceId)]
   [NotMapped, JsonIgnore]
   public List<PoPoint> PoPoints { get; set; } = [];
   ```

一个节点每次只测一个点时，声明 `[FlowAction(..., PointSource = PoPoint.SourceId)]`，从 `data.CurrentPoint` 取得配置，用 `data.RecordPoint(r => r.PoPoints, new PoPoint { PowerMilliwatts = measuredPower });` 提交。如果一次扫描的分析会产出多个点，则遍历 `data.PointPlan.Points(PoPoint.SourceId)`，用 `data.RecordPoint(r => r.PoPoints, point, result)` 显式指定当前计划里的点。两种写法都会核对目标集合的来源和点身份。需要和 Vf 一样自动应用计量补偿时，在 Common 的结果 DTO 中实现内部契约 `ICompensatedMeteringResult`，写入时传原始值。

独立条件列表也可以通过 `[PointSource(id, nameof(条件类型.点集合属性))]` 声明。对应元素应继承 `PointConditionBase`、保有稳定 `PointId`，需要界面实时同步时使用可观察集合。单独建新条件页面还需要 MVVM、导航、权限与语言资源。若新测量只给已有计量类别添加算法，沿用计量工作台与现有条件类型。参见[集合接入说明](BarChip.View/分档扩展与集合来源接入说明.md)与 [Vf 完整案例](BarChip.View/Vf电压测量点接入说明.md)。

### 10.5 让设定值出现在模板配置

以下是 [LivCondition.cs](BarChip.Common/Models/Conditions/LivCondition.cs) 的现有代码。界面通过 `TestConditionViewModel.Parameters` 绑定 `Parameters.StartCurrent`，Action 通过 `data.Settings.LivCondition?.StartCurrent` 读本次启动快照。

```csharp
[CsvTemplateField("UiStartCurrent", Id = "StartCurrent", Unit = "mA")]
public double StartCurrent { get; set => SetProperty(ref field, value); }
```

设定值按当前工位生成 CSV 条件候选，编译成该次报告使用的固定值。需要给逐点设定项加字段时，在真实配置点类上加同一特性。条件字段缺少父对象时目录不生成该项，已配置但值为空时仍可输出空值。设定值与实测值应独立建模，例如设定 `StartCurrent` 和实测 `Ith` 可放在同一报告的不同列。

`CsvTemplateField.Id` 决定模板字段身份，`Grade.Id` 决定判定指标身份。两者独立，示例沿用相同的可读 ID。`Name` 用作默认列名，`DisplayName` 用作字段库说明，二者都可以引用语言资源键。文件级和 Chip 级公共字段的实际赋值入口见[模板字段与数据填充](BarChip.View/模板字段与数据填充说明.md)。

## 11. 新增 Action 并接入曲线

### 11.1 一个能直接试运行的 Action

将下列类保存到 `BarChip.Flow/Actions/ThresholdCurveDemoAction.cs`。它展示模拟采样、暂停、取消和分段推送。LIV 节点接入 Ith 实测结果的写法见第 12.3 节。

```csharp
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

[FlowAction(ActionId, "阈值曲线演示", Display = "生成阈值电流示例和功率曲线",
    SupportsScript = true, RequiresCurve = true,
    Icon = "Liv", Availability = FlowActionAvailability.Demonstration)]
public sealed class ThresholdCurveDemoAction : BaseAction
{
    public const string ActionId = "example.threshold-curve";
    public override string Name => "阈值曲线演示";

    [FlowParameter("阈值电流 (mA)", DefaultValue = 20d, Minimum = 0, Maximum = 100, Order = 1)]
    public double ThresholdMa { get; set; } = 20d;

    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        var data = context.GetData<OperationRunData>();
        for (var currentMa = 0; currentMa <= 100; currentMa += 5)
        {
            await context.WaitIfPausedAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var powerMw = Math.Max(0d, currentMa - ThresholdMa) * 0.7d;
            data.AppendCurrentCurvePoint("po", currentMa, powerMw, "前光功率 (mW)");
        }

        context.Log($"Chip {data.ChipNumber}，Ith = {ThresholdMa:G} mA");
    }
}
```

### 11.2 在界面配置和验证

1. 构建并重启应用。在目标工位的流程动作库中搜索 `example.threshold-curve`，放在开始与结束之间，连好正常出口。编辑器从 `FlowParameter` 显示 `ThresholdMa`，参数按属性名保存。
2. 在同一工位的「曲线坐标」创建「阈值演示」类型，添加 X 轴「电流 (mA)」和 Y 轴「前光功率 (mW)」。为 Series 选择这两根轴，将 `SourceKey` 填为 `po`，在曲线来源中选择「阈值曲线演示」，保存配置。
3. 试运行检查节点执行、日志和曲线。若需要验证 Ith 报告，在流程中放置 LIV 节点及内置 CSV 节点，选择该 LIV 节点的 Ith 列，保存模板后从生产页勾选「记录为模拟」并跑完一根 Bar。
4. 新动作放在已扫描的 Flow 项目即可自动发现。自建程序集时，在 [FlowRuntimeModule.cs](BarChip.View/Profiles/FlowRuntimeModule.cs) 的 `FlowServiceRegistration.Register` 调用追加该程序集。目录创建后每个节点通过 Prism 解析自己的 Action 实例。`ActionId` 是已保存流程和图表依赖的键，属性名是已保存节点参数的键。

`BaseAction` 提供「是否启用」参数。禁用由执行器跳过。允许脚本的节点可切换到脚本模式，脚本代替本轮节点的原生执行。`RequiresCurve = true` 时每次实际执行都要上报当前图的曲线。`PointSource` 控制逐点执行。`ActionTimes` 是通用扫描次数键，使用 1–5。每个 LIV 节点固定执行一次，多次采集对应多个流程节点。条件节点用 `context.SelectOutput(FlowOutput.Success)` 或 `context.SelectOutput(FlowOutput.ConditionNotMet)` 选路。

### 11.3 曲线批量写入

已有数组时可用下面的写法替换循环。每个通道与同批 X 数组对齐，`SourceKey` 与当前工位曲线配置完全一致。`RecordCurrentCurves` 整批替换当前图表的数据，`AppendCurrentCurvePoints` 适合持续收到批次的采集。

```csharp
var currentMa = new[] { 0d, 20d, 40d };
var voltageV = new[] { 0d, 1.4d, 1.6d };
var powerMw = new[] { 0d, 0d, 14d };
data.RecordCurrentCurves(currentMa, new OperationCurveChannel[]
{
    new("voltage", voltageV),
    new("po", powerMw)
});
```

同一 Action 经过多个节点、扫描或配置点时，`CurrentChartKey` 会切到相应图表。`BeginChip`、`BeginAction` 和 `EndAction` 由执行器管理。Axis 和 Series 的样式只在工位配置和渲染层维护。当前生产界面的光谱分区与 Overlap 采用光谱点来源 `osa`，其他新来源也可正常生成独立图表。详见[曲线配置与扩展](BarChip.View/新增图表类型接入说明.md)。

## 12. Action 读取参数、申请设备和保存图片

### 12.1 参数从哪里来

| 所需内容 | 编译型 Action 中的入口 |
| --- | --- |
| 节点参数 | `[FlowParameter]` 标注的属性，例如 `ThresholdMa` |
| 本次工位测试条件 | `context.GetData<OperationRunData>().Settings`，含 LIV、EA、SOA、IRVR、光谱、计量、温控及校准 |
| 当前 Chip、轮次、扫描号 | `data.ChipNumber`、`data.TestRunId`、`data.ScanNumber` |
| 当前逐点条件 | `data.CurrentPoint?.Configuration<CustomConditionItem>()`，类型按实际点模型选择 |
| 同一颗 Chip 的前序产物 | `data.Result.LivResults`、`data.Result.OsaPoints` 等 |
| 工位设备绑定与判定规则 | `context.GetStationSettings<IStationHardwareBindings>()` 或 `context.GetStationSettings<IResultEvaluationSettings>()` |
| 宿主传入的公共配置 | `context.GetCommonSettings<T>()`，`T` 必须与创建运行器时提供的类型兼容 |

采集代码可以读取原始 EA 配置行或指定类别的测量点。`EaScans` 保留原表格顺序及各行的启用状态。

```csharp
var data = context.GetData<OperationRunData>();
var eaRows = data.Settings.LivCondition?.EaScans;
var vfPoints = data.PointPlan.Points(VfPoint.SourceId);
// 示例选取名为「常温 LIV」的唯一上游节点，得到节点 ID 后按 ID 取值。
var sourceNodeId = data.PointPlan.Points(LivScanResult.SourceId).Single(p => p.Name == "常温 LIV").PointId;
var previousIth = data.Result.LivResults.SingleOrDefault(scan => scan.PointId == sourceNodeId)?.Ith;
context.Log($"Vf 配置点 {vfPoints.Count} 个，Ith {previousIth:G} mA");
```

开始节点执行于首颗 Chip 之前，普通采集节点才有对应的 Chip 和图表上下文。数据按工位与 Bar 捕获，运行时按只读约定使用配置，结果写回 `data.Result`。后续工位如果需要查询上一工位已提交数据，从两张表按轮次、芯片和工位取值，当前工位运行数据不会自动注入别的工位结果。详见[运行参数说明](BarChip.Flow/运行参数接入说明.md)。

### 12.2 从工位取得真实仪表

在「系统设置 → 硬件配置」登记并连接实物，在「工位配置」绑定设备并为 LD 输出分配源表和通道。下面的方法放在通过构造函数接收 `IStationHardware hardware` 的 Action 内，使用 `BarChip.Hardware.Abstractions`。

```csharp
public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
{
    var bindings = context.GetStationSettings<IStationHardwareBindings>();
    var (binding, channel) = bindings.FindSource(StationSourceRole.LdOutput)
        ?? throw new InvalidOperationException("请配置工位的 LD 输出源表和通道。");

    using var devices = await hardware.AcquireAsync(context, new[]
    {
        new StationDeviceRequest(StationDeviceKinds.SourceMeter, binding.Key)
    }, cancellationToken);

    var source = devices.GetSourceMeter(binding.Key);
    context.Log($"源表 {binding.Key}，配置通道 {channel}");
}
```

需要多台设备时将请求放在同一数组中，然后在同一个租约中用对应 Key 调用 `GetSourceMeter`、`GetSpectrometer`、`GetMotionController`、`GetOpticalSwitch` 或 `GetElectricalSwitch`。同一实物即使被不同工位绑定，也按设备 ID 互斥。租约释放后不得继续使用驱动对象。启用源表输出的实现应在释放租约前停止输出。接入支持通道接口的型号时，优先参考 `SourceMeterMeasurements.Measure` 和 [Instrument 的通道测量示例](Instrument/README.md)，其中包含结果读取和停止输出的异常处理。

### 12.3 在流程 C# 脚本访问设备与节点参数

脚本全局提供 `Context`、`Parameters`、`Hardware` 和 `CancellationToken`。下面可以放入「Liv测试」节点的脚本。工位需要有 `smu1`。示例写入固定的演示值并发布曲线，接入实测时用采集和计算结果替换演示值。

```csharp
var data = Context.GetData<OperationRunData>();
var thresholdMa = 30d;
await Context.WaitIfPausedAsync(CancellationToken);
using (var devices = await Hardware.AcquireAsync(Context, new[]
{
    new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1")
}, CancellationToken))
{
    var source = devices.GetSourceMeter("smu1");
    Context.Log($"源表通道数 {source.ChannelCount}");
    data.RecordLivResult(new LivScanResult { Ith = thresholdMa });
    data.AppendCurrentCurvePoints("po", new[] { 0d, thresholdMa + 20d }, new[] { 0d, 14d });
}
```

脚本中的字面量请求可被 `StationDeviceUsage` 识别，供启动前检查和引用展示。动态 Key 仍由 `AcquireAsync` 在运行时校验。设备调用受真实驱动约束，脚本编译只检查代码，试运行仍可发生设备操作和文件写入。

### 12.4 保存当前图和指定图

在采集节点提交曲线之后调用。下面的文件名包含轮次、工位、Chip、节点和扫描号，同一逐点节点还附带点 ID。使用 `System.IO`。

```csharp
var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
    "PSS BAR", "CurveImages", data.TestRunId.ToString("N"));
var stem = $"{data.StationId:N}_{data.ChipNumber}_{data.CurrentNodeId:N}_{data.ScanNumber}";
if (data.CurrentPoint is { } point)
    stem += $"_{point.PointId:N}";
var imagePath = data.SaveChartImage(Path.Combine(folder, stem + ".png"),
    width: 1200, height: 720, format: "png");
context.Log($"曲线图片 {imagePath}");
```

后续同一颗 Chip 的 Action 可以按配置名查找前面的图。下例要求曲线类型名为「阈值演示」，采集节点名为「阈值曲线演示」。

```csharp
var imagePath = data.SaveChartImage(Path.Combine(folder, "threshold.jpg"),
    chartName: "阈值演示", nodeName: "阈值曲线演示", scanNumber: 1);
```

命名可用曲线类型名、节点名或完整图标题。同名图用 `nodeName`、`scanNumber`、`pointName` 缩小到一张，也可传入已知的 `chartKey`。目标图必须已在当前 Chip 上报数据，下一颗开始时会清空运行曲线。`SaveChartImage` 默认 500 × 300、JPG，支持 PNG、JPEG、BMP、WebP 和 SVG，父目录会创建，返回绝对路径，同一路径会覆盖。View 的 `OperationChartImageExporter` 使用工位配置离屏绘制。界面右键保存是独立入口，使用当前图表视口。

## 13. 权限、主题与设计器

权限以用户、角色、模块及规则建模，采用默认拒绝、拒绝优先和祖先规则继承。菜单及页签按权限筛选，`PermissionNavigationLoader` 检查直接导航，保存和执行命令仍应通过 `PermissionSession.Demand` 检查。UI 的隐藏或禁用不替代执行入口鉴权。

业务资源入口为 `BarChip.View/Resources/Resources.xaml`，共享资源由 `BarChip.Share` 组织。主题颜色使用动态资源，以便打开的页面、图标和弹层实时切换。语言资源位于 `BarChip.Language/Languages`。

视图根元素统一声明 `d`、`mc` 及 `mc:Ignorable="d"`，使用：

```xml
d:DataContext="{d:DesignInstance Type=vm:CurvilinearViewModel, IsDesignTimeCreatable=False}"
```

它为设计器提供绑定类型，不实例化依赖容器、文件或设备的业务 ViewModel。`DialogHostView` 使用专用的 `DialogHostDesignModel` 描述宿主内容。设计器资源入口与运行时资源保持一致，类型提示与样式预览分别由这两套机制提供。

## 14. 阅读和维护顺序

先读 `App.xaml.cs` 的组合注册，再沿 `AppContext → StationCondition → FlowConfiguration → FlowDefinitionBuilder → OperationRunData` 阅读运行链路。查看图表时沿 `PlotTypeDefinition → OperationChartInstances → OperationPlot → ConfiguredPlotRenderer`；查看模板时沿 `CsvFileInfo / CsvChipInfo → CsvPublicFieldCatalog → CsvReportData → CsvTemplateDefinition.Compile → CsvExport.Document`。

XAML 使用四空格缩进，元素和属性分行。业务结果与条件通过 ViewModel 绑定。控件行为复用附加属性或 Behavior，主题和通知沿用共享资源。方法和模型注释说明用途、单位及身份，跨层维护约定集中写入文档。

| 现象 | 从哪里查起 |
| --- | --- |
| 能在模板选字段，但分档或合格页没有 | 检查数值成员的 `Grade.Id`、集合来源和是否有配置点，展开左侧组并启用指标 |
| 能选指标，但导出是空值 | 检查 `CsvTemplateField`、按实际工位和点 ID 编译的列、Action 是否填结果、轮次是否完整和实际走到 CSV 节点 |
| 页面有图，采集时没曲线 | 检查图表关联的 Action ID、当前节点及轮次、Series 的 `SourceKey`、轴范围和点是否有限 |
| 报找不到设备 | 检查运行工位、设备分类和流程 Key，确认已连接且该型号注册了真实驱动 |
| 按图名保存时有多个匹配 | 使用节点名、扫描号和点名定位到唯一配置，或用采集节点的实际运行图表键 |
| 加了单值后生产库提示缺少字段 | 根据实体和存储映射核对 `TestResult` 的列，先对开发库验证结构变化 |

修改后先构建，再用单工位试运行检查动作、参数、点位和曲线。验证报告时，从生产页完成一根 Bar 并核对实际 CSV 行。修改持久化时，模拟后续工位失效并核对前序结果。涉及实机输出、停止、共享设备和信号协作时，用对应型号验证清理行为。

各项目 README、验证入口及常用命令集中在 [根目录文档索引](README.md)。
