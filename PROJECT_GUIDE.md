# BarChip 综合技术说明

本文以当前 `BarChip.sln` 和源码为准，介绍技术选型、模块职责以及曲线、流程图、CSV 模板等核心机制。日常构建入口见 [README](README.md)，模块关系见 [软件结构图](SOFTWARE_ARCHITECTURE.md)。

## 1. 项目解决什么问题

BarChip（界面名称 PSS BAR）是面向 Bar 芯片测试的 Windows 桌面软件。配置以“测试型号 → 工位 → 测试条件与流程”组织；生产界面按料盒、Bar、Chip 展示任务、结果和曲线。硬件目录集中维护设备，工位通过稳定键引用设备，动作从运行上下文取得配置和设备访问权。

目前框架、编辑器和配置能力比部分测试算法更完整。`LivScanAction` 当前生成演示曲线，通道键为 `voltage` 和 `po`；`IrVrAction` 也使用模拟采样点演示流式曲线；`EaScanAction` 仍为空实现；`OsaScanAction` 已演示源表和光谱仪联合申请，但没有完整的光谱采集算法。看到曲线或动作节点不代表对应仪器算法已经完成。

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
| Serilog | 见 `BarChip.Share.csproj` | 控制台、调试和文件日志 |
| AutoMapper | 16.2.0 | 对象映射配置 |
| System.Threading.Channels | 8.0.0 | TCP 请求队列和顺序消费 |
| NI VISA / CsWin32 | 仓库引用的 NI 程序集 / 0.3.321 | 仪器访问和 Windows API 声明生成 |

CSV 写入由 `FileOperation.Csv` 自行实现转义、格式化和文件写入，当前项目没有 CsvHelper 包引用。主程序当前为 `AnyCPU`；实际仪器部署还需满足所用 NI 驱动的安装和位数要求。部分项目使用 C# 12 和预览语法，构建应使用支持这些语法的 SDK，不能仅凭目标框架安装 .NET 6 SDK。

## 3. 模块分层与启动

`BarChip.App` 是组合入口：读取日志配置，注册映射、数据库工厂、主题、硬件运行时、权限服务和导航模块。`BarChip.View` 负责业务编排及界面；`BarChip.Flow` 将配置转换为业务动作；`FlowEngine` 只关心执行顺序、上下文、暂停、取消和日志。

硬件分为三层：`BarChip.Hardware.Abstractions` 声明设备绑定和租约；`BarChip.Hardware` 管理连接、驱动和占用；`Instrument`、`Spectrometer`、`TcpCommunication` 实现不同设备能力。配置通过 `FileOperation` 保存，数据库操作通过 `BarChip.Data.Abstractions` / `BarChip.Data` 提供。

主导航和工位条件导航在 `BarChip.View/Profiles/NavigationModules.cs` 注册为按需模块。菜单配置位于 `BarChip.View/Settings/menus.json`；`code` 是权限编码，`viewName` 是 Prism 导航名，两者分别用于授权和路由。登录成功后显示首页，重型参数和设备加载由相应服务初始化。

## 4. 型号、工位与草稿为什么能够隔离

主要入口是 `Store/TestModelStore.cs` 和 `Store/AppContext.cs`。默认配置根目录为 `%LOCALAPPDATA%/Pss/Storage`，测试型号位于：

```text
TestModels/
  index.json                         型号目录及当前激活型号
  models/<型号 GUID 的 N 格式>/
    Param.json                       测试条件、工位、流程等
    PlotTypes.json-stations.json     按工位 GUID 保存的曲线库
    CsvDocumentTemplate.json         当前型号的 CSV 文件模板
```

`PlotTypes.json` 是旧公共曲线库的兼容迁移来源。工位曲线存储实际由 `StationPlotConfigurationStore.StorageKey` 生成：在原键后追加 `-stations.json`。迁移只在新文件不存在时执行，之后新增工位从空库开始。

编辑器维护草稿和保存基线。`IModelDraft` 参与统一保存、型号切换；`IModelDraftCheckpoint` 允许在切换失败时恢复草稿。工位曲线页额外按工位缓存编辑器状态，因此切换工位不必先把未完成配置写入磁盘。

型号复制会重新生成工位和测量点身份，再同步重映射曲线库及模板引用。这里使用 GUID，而非名称、列表下标或界面排序；改名和重排不会改变身份。文件写入采用临时文件替换，内存中的已保存状态在写入成功后更新。多个配置文件的统一保存不等同于跨文件数据库事务。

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

源表配置的“来源”与曲线数据来源属于不同机制。`Instrument/Metadata/InstrumentModelCatalog.cs` 通过型号元数据发现驱动；`Instrument/Models/SourceRanges.cs` 定义电流、电压、光功率、背光等角色的能力档位和用户配置。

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

入口为“测试参数 → 公共参数 → 模板配置”。页面是原生 WPF；脚本编辑器的 WebView2 不参与模板页面。

### 8.1 编辑规则与输出模板分离

`CsvTemplateDefinition` 保存操作员理解的分组规则：公共字段、共用指标、选中工位和配置点快照、顺序、表头覆盖和格式。`Compile` 将这些规则展开为 `FileOperation.Csv.CsvDocumentTemplate`：文件说明行 `PreambleRows` 加最终数据列 `Columns`。一份指标用于所有选中工位，点位结果按各工位对应来源的全部配置点展开，不保留逐工位例外或排除列规则。

持久化文件的 `Designer` 保留分组编辑状态，`Columns` 保存最终可执行列。导入时从编辑定义重新生成输出列，避免界面规则与导出列不一致。列键由工位 ID、点位 ID 和指标属性名组成；公共列使用自己的稳定键。工位或测量点改名、排序不会使列关联漂移。

左侧两个页签分别选择公共字段与工位/指标，右侧预览中行尾直接编辑或移除。行和列使用抓手拖拽，工位标题支持整组拖拽，插入线指示前后位置；`ColumnOrder` 保留组内排列和隐藏列，新指标优先插入所属工位。表头点击后在窗口草稿中改名，应用才改变模板。统一格式由预览右上角图标展开，界面搜索和展开状态不写入模板。

### 8.2 字段如何取值

| 来源 | 值来自哪里 | 示例用途 |
| --- | --- | --- |
| `Literal` | 模板固定文本 | 报告说明 |
| `Document` | 当前文件级公共快照 | Bar 编号、历史测试人员与时间 |
| `Common` | 当前 Chip 数据行 | 芯片号、槽位号、逐行计算字段 |
| `Test` | 当前行中匹配工位键的结果对象 | `Result.Ith`、光谱点指标 |

测试导出字段通过 `ResultItem` / `OsaPoint` 的 `[ExportName]` 发现，导出名称、显示说明、单位和字段身份分别由该特性的 `Name`、`DisplayName`、`Unit`、`Id` 提供；不读取 `[Grade]` 的指标展示信息。集合身份只用于定位测量点结果，不自动加入表头或选项说明。公共字段数据契约位于 `BarChip.Common/Models/Csv/`，由 `CsvFileInfo` / `CsvChipInfo` 的 `CsvField` 标注定义，`CsvFieldMetadata` 统一发现结构，View 的 `CsvPublicFieldCatalog` 补充标题和绑定。页面直接设置每个字段的输出位置，不再登记全局对象、逐行回调或维护重复的 `StandardFields`。

`CsvFileInfo` 的值由业务创建对象时明确填写，系统信息也作为属性提供；`CsvChipRecord` 每条代表一颗 Chip，包含 `CsvChipInfo` 和若干 `CsvStationResult(StationId, ResultItem)`。`BarChip.Flow.Export.CsvReportData` 统一复制公共属性及结果快照，转换成 FileOperation 的导出输入。依赖方向是 `View → Flow → Common` 和 `View / Flow → FileOperation`；Common 不引用导出实现和界面，Flow 不引用 View。Action 使用当前任务传入的模板与报告数据，不读取 View 的 `AppContext`；本次报告数据每次创建，不注册为单例。模板只保存字段身份、名称、位置和格式，历史人员、批次和测试时间由实际记录提供。详细来源及赋值示例见 [模板字段与数据填充](BarChip.View/模板字段与数据填充说明.md)。分层不改变字段身份，编辑定义仍为版本 5，已保存模板无需重建。

### 8.3 预览、导出和当前接入范围

`PreviewDocument` 与 `ExportDocumentAsync` 经过同一解析逻辑，统一处理空值、数字/日期格式、CSV 引号和换行转义。导出先写临时文件，再替换目标文件。每次文档导出生成完整文件；旧 `ICsvExport` 的追加模式是另一套接口。

模板页的三颗 Chip 预览是构造的示例数据。生产报告通过实际路线经过的 `CsvExportAction(ICsvReportExporter)` 节点启用，遍历时记录延迟请求。Bar 测试和结束处理完整成功后，读取模板并由 `OperationViewModel.Csv.cs` 从 `bar.Chips.Records` 组装报告，再执行一次收尾导出。依次模式使用本任务工位结果，独立模式只使用自己的结果；未经过的节点、提前结束、停止和失败不导出。输出使用“文档\PSS BAR\Reports”，不同轮次使用独立文件名。

生产页手动 `OperationViewModel.Export` 仍调用 `CreateCsv` / `OperationExportService.Save` 输出固定结果列表。正式报告的数据生命周期、构造函数注入与字段赋值见 [模板字段与数据填充](BarChip.View/模板字段与数据填充说明.md)，通用接口见 [CSV 文件模板](FileOperation/Csv/DOCUMENT_TEMPLATE.md)。

## 9. 合格判定、分档与结果保存

`BarInfo`、`ChipInfo` 组织实物身份；`ResultItem` 保存单颗芯片、单个工位的一次完整测试记录及产品信息快照，`BarTestRun` 保存本轮计划，`ChipTestSummary` 保存最终结论与来源结果 ID。详细约束见 [测试数据模型说明](BarChip.Common/测试数据模型说明.md)。这些模型不自动接入数据库插入流程。`OsaPoint.PointId` 将光谱结果与配置点关联。`IResultEvaluationSettings` 从工位配置生成规则计划，业务通过 `EvaluateQualification` / `EvaluateGrades` 使用。

合格范围为闭区间 `[Min, Max]`，分档区间为左闭右开 `[Min, Max)`。缺失点、重复点、空值或非有限数值不能当作零；空合格计划不产生“自动合格”结论。分档匹配、未匹配、冲突与无效结果分别保留状态，分档本身不替业务决定整颗 Chip 的最终结论。批量数据需要同一规则时，先创建计划，再复用接收计划的重载。

`Snapshot` 用于保留历史结果，避免下一次测试修改同一个对象。生产统计使用 `SessionProductionStatistics`，范围为当前会话；当前没有默认自动入库。业务需要持久化时，注入 `IDatabaseServiceFactory`，选择连接，再通过 `IDataService` 操作实体，见 [数据库使用说明](BarChip.Data/README.md)。

## 10. 权限、主题与设计器

权限以用户、角色、模块及规则建模，采用默认拒绝、拒绝优先和祖先规则继承。菜单及页签按权限筛选，`PermissionNavigationLoader` 检查直接导航，保存和执行命令仍应通过 `PermissionSession.Demand` 检查。UI 的隐藏或禁用不替代执行入口鉴权。

业务资源入口为 `BarChip.View/Resources/Resources.xaml`，共享资源由 `BarChip.Share` 组织。主题颜色使用动态资源，以便打开的页面、图标和弹层实时切换。语言资源位于 `BarChip.Language/Languages`。

视图根元素统一声明 `d`、`mc` 及 `mc:Ignorable="d"`，使用：

```xml
d:DataContext="{d:DesignInstance Type=vm:CurvilinearViewModel, IsDesignTimeCreatable=False}"
```

它为设计器提供绑定类型，不实例化依赖容器、文件或设备的业务 ViewModel。`DialogHostView` 使用专用的 `DialogHostDesignModel` 描述宿主内容。设计器资源入口与运行时资源保持一致，类型提示与样式预览分别由这两套机制提供。

## 11. 阅读和维护建议

先读 `App.xaml.cs` 的组合注册，再沿 `AppContext → StationCondition → FlowConfiguration → FlowDefinitionBuilder → OperationRunData` 阅读运行链路。查看图表时沿 `PlotTypeDefinition → OperationChartInstances → OperationPlot → ConfiguredPlotRenderer`；查看模板时沿 `CsvFileInfo / CsvChipInfo → CsvPublicFieldCatalog → CsvReportData → CsvTemplateDefinition.Compile → CsvExport.Document`。

XAML 使用四空格缩进，元素和属性分行。方法注释采用简短 `summary`，参数、返回值说明各自用途；模型属性说明业务含义、单位或标识用途。长篇架构解释集中写在文档，避免为每个方法重复堆砌 `remarks` 和 `exception`。修改后执行解决方案构建，涉及 XAML 时在开发环境中人工检查相关页面的绑定、交互和主题。独立自动化测试项目已移除。

各项目 README、验证入口及常用命令集中在 [根目录文档索引](README.md)。
