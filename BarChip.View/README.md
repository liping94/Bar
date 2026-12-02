# BarChip.View

WPF 界面与业务编排层。页面采用 Prism 区域导航，命令和属性通知使用 Prism 与 CommunityToolkit.Mvvm，常用控件来自 HandyControl。

## 目录职责

| 目录 | 主要内容 |
| --- | --- |
| `Views` / `ViewModels` | 页面、交互及编辑状态；子 ViewModel 按功能分组 |
| `Conditions` | 测试计划、工位、生产设置和显示设置，测试条件业务模型来自 Common |
| `Models` | 曲线类型、CSV 模板、硬件数据、只读选项和预览记录 |
| `Enums` | 页面状态、显示范围及交互模式枚举 |
| `Validation` | 数据注解的通用字段校验和本地化提示入口 |
| `Utils` | 集合通知等界面工具 |
| `Services` | Csv、Devices、Evaluation、Operation、Plots、Stations、Appearance、Navigation、Diagnostics 等宿主适配 |
| `Store` | `AppContext`、测试计划及草稿协调 |
| `Profiles` / `Settings` | 模块导航注册与菜单定义 |
| `Uc` | ScottPlot 渲染、矩阵、计量卡片和交互行为 |
| `Resources` | 业务样式、模板与作用域资源 |
| `FlowEditorWeb` | 仅供 C# 脚本窗口使用的 Monaco 资源 |

页面 ViewModel 保留在 `ViewModels` 根目录，编辑器、节点和行级 ViewModel 放在 `Calibration`、`Csv`、`Database`、`Evaluation`、`Flow`、`Operation`、`Plots`、`TestModels` 子目录。类型与文件统一使用 `ViewModel` 后缀，命名空间对应目录；页面的 partial 文件只拆分该页面自身职责。完整分类依据和维护入口见 [ViewModel 目录整理](ViewModel目录整理说明.md)。

## 核心实现入口

生产页底部的 [测试记录列设置](测试记录列设置说明.md) 说明公共列、工位单值和测点候选、合格着色、同轮跨工位行对比和新增结果字段的接入方式。

生产页的「今日良率」入口位于 [OperationView.xaml](Views/OperationView.xaml) 的工具栏中。`YieldToggle` 是 `ToggleButton`，`YieldPopup` 紧跟在它下面，两者双向绑定到 `OperationViewModel.IsYieldOpen`。打开时查询当日统计，再点按钮、点击弹层外、按 Esc 或离开生产页会收起弹层。`PopupAnchor.FollowPlacementTarget` 在窗口移动或工具栏重排时保持弹层对齐按钮。

「记录为模拟」绑定 `RecordSimulation`，启动任务时固定记录类别，默认正式。「生产统计」弹层的「模拟数据」绑定 `ShowSimulationStatistics`，切换后按当前时间范围查询该类别。顶部「今日良率」显示当天正式数据的良率。

生产统计的环形图使用 HandyControl `CircleProgressBar`，通过 `ProductionSummary.YieldPercent` 显示已判定 Chip 的合格比例，绿色圆弧表示 OK，剩余红色轨道表示 NG。中心显示良率，底部显示 OK / NG 数量；无判定数据时显示空状态。尺寸、圆弧厚度和主题画刷集中在 `Resources/Styles/Operation.xaml` 的 `OperationYieldRing` 样式中。扩展统计展示时复用汇总模型的数值属性；`OperationYieldPlot` 仅在柱状图模式下创建 ScottPlot，切回环形图、关闭浮层或无数据时释放实例。

曲线由 `PlotTypeConfiguration` 描述，`StationPlotConfigurationStore` 按工位持久化，`OperationChartInstances` 结合流程来源创建实例，`OperationPlot` 与 `ConfiguredPlotRenderer` 渲染。Action 来源键、运行图表键、Series 数据键分别承担不同的匹配职责。

生产页采用“工位 → 流程节点图表组 → 扫描 / 测量点”：所有工位按宽度排列，每组独立跟随、原位查看和放大。进入光谱后仍保留 LIV 等已完成节点。多工位使用独立滚动的网格卡片，运行按钮直接显示；图表自身的问题只在图内提示，采样刷新保留绘图表面。测试记录按单颗 Chip / 工位显示实际测量指标，只操作结果表，不联动图表；历史查询入口已移除。工位卡片底部不显示整根进度和孔位 / Chip 数量说明，右侧料盒支持收起以释放横向空间。料盒默认全部选择，“指定”和“框选”开关互斥：指定按输入范围生效，框选才允许点选、拖选，取消开关恢复全选。单元只显示槽号、Bar 编号和选中底色。Chip 选择使用与“工位 / 曲线对比”同排的芯片条，按当前组数量和可用空间调整按钮宽度，支持分组和编号定位；浮层设置入口提供未测、NG、Pass 背景色并保存为全局显示偏好，实际测试判定更新时同步变色。测试期间可以调整下次的料盒选择。已装料的 Bar 在任务结束后可以按当前模式再次测试。料盒规格各自保存每根 Bar 的 Chip 数，切换后同步重建当前 Bar / Chip。实现与维护见 [多工位图表监控](多工位图表监控说明.md)。

流程画布使用 Nodify。`FlowConfigurationViewModel` 编辑配置，Flow 类库的 `Runtime/FlowRuntimeServices` 连接动作目录、脚本和工位构建器，`Operation/OperationExecutionService` 负责生产执行。Flow 的 `Metadata/FlowActionIcon` 提供图标来源，View 的 `ViewModels/Flow/FlowActionIconSource` 将其转换为 WPF 图标。`Profiles/FlowServiceRegistration` 负责组合 Prism 依赖。文件放置及完整依赖边界见 [目录职责与依赖约定](../FILE_LAYOUT.md)。

流程画布的 Action 库和节点属性栏占满工具栏上方的同一行，两侧面板的上下边缘对齐。节点属性表单超出面板时可以滚动，标题与关闭按钮留在顶部。名称、Action 参数及执行方式复用 `Resources/Styles/Flow.xaml` 的字段样式。布尔参数按复选框显示，字段帮助使用悬浮提示。

侧栏和应用内弹窗的标题栏关闭按钮复用 `BarChip.Share/Styles/Button.xaml` 中的 `ButtonPanelClose`。样式统一小号 `×` 字形、悬浮和键盘焦点效果，各视图绑定自己的关闭命令并可按标题栏布局调整按钮占位。

主窗口侧栏的「关于我们」打开 `AboutUsView`。`AboutUsViewModel.Info` 绑定 `BarChip.Common.AppInfo` 中的应用名称、版本、构建时间和版权，界面文案在 `BarChip.Language` 的中英文资源中维护。构建时 `BarChip.App.csproj` 将 UTC 时间写入入口程序集的 `BuildTimeUtc` 元数据，弹窗按本机时区显示。发布时可用 `-p:BarChipBuildTimeUtc=2026-12-01T01:10:00.0000000Z` 固定构建时间。修改应用名称或版权时统一更新 `AppInfo`，软件版本从入口程序集读取。

「计划配置」通过 `PlanConfigurationRegion` 承载启动预检和 CSV 模板。新增计划级编辑器时，在 `PlanConfigurationView`、导航模块及 `ApplicationPermissions` 中登记入口，以 `IPlanConfigurationDraft` 参与切换计划时的草稿处理，并用 `TestPlanFile.UpdateAsync` 提交对应的计划片段。CSV 编辑器通过 `CsvTemplateDefinition.Compile` 将逐列绑定、表头规则和文件开头编译为通用文件模板。

Action 库按 `FlowActionAttribute.Name` 显示名称；CSV 动作显示为“CSV 数据导出”。搜索同时匹配名称、用法、Action Id、C# 类名及当前语言的文案，输入 `CSV`、`builtin.csv-export` 或 `CsvExportAction` 均可定位此动作。修改动作目录后需重新构建并启动应用，目录在流程模块加载时创建。

生产任务启动时冻结已保存模板、公共参数和参与工位的条件。实际经过「CSV 数据导出」节点且整根 Bar 完成后，使用本次 Chip 记录导出一次。独立任务只使用本次工位的结果。输出目录由「系统配置 → 数据存储」提供。字段来源见 [模板字段与数据填充](模板字段与数据填充说明.md)。

流程画布以位置、符号、颜色及线型区分出口：右侧蓝色继续路线、底部红色 ! 点线；条件出口为右上绿色 ✓ 实线、右下橙色 ✕ 虚线。不常驻显示正常／异常文字，悬停查看用途。选中及改接保留出口语义，输入支持多线汇合。开始和结束每根 Bar 各一次，所有中间节点按每颗 Chip 执行，不提供执行阶段选择。信号目标下拉框来自当前型号的等待节点，不另设信号配置页面。`OperationViewModel.Coordination.cs` 持有同一料盒的信号会话并处理组内联动取消，下次正常“开始”自动恢复已停止的失效协作组。试运行会话独立，面板支持手动发送测试信号；“提前结束”独立显示并保留部分记录。配置和维护说明见 [工位协作与分支流程](../BarChip.Flow/工位协作与分支流程.md)。

生产开始或进入流程编辑器时，按需加载 `Profiles/FlowRuntimeModule`。该模块先调用 `FlowServiceRegistration.Register`，注册动作目录、脚本服务及通过容器创建独立 Action 的工厂，再注册 Flow 类库的 `OperationExecutionService`。运行服务要求宿主在构造时提供 Action 工厂；新增动作程序集统一追加到此调用中。首页延迟加载由 `Services/Operation/OperationExecutionFactory` 负责。

`AppContext` 协调型号切换、统一保存及草稿恢复。设备目录变化通过 `SourceRangeSynchronizationService` 同步所有工位的档位引用，即使对应条件页面尚未打开也会同步。

「测试参数」工位列表上方的「公共参数」用于编辑当前计划共用的 Chip 与 Bar 规格、定位与打点、电压判定与 LIV 恒流检查。首颗识别偏移以像素为单位。点击工位可返回工位条件。「保存全部」保存当前计划；NG 打点和 LIV 恒流检查关闭时仍保留各自的数值。

`ProcessCondition.CommonTestSettings` 持有计划级字段。每根 Bar 的 Chip 数沿用当前料盒规格 `ChipsPerBar`，保存后运行页按新颗数刷新料盒布局。复制计划时可单独选「公共参数」，料盒规格随「运行默认值」复制。扩展字段时同步更新 `CommonTestSettings`、公共参数页绑定和中英文资源，字段提示与保存共用模型校验。Action 的读取方式见[运行参数接入说明](../BarChip.Flow/运行参数接入说明.md#读取公共参数)。

「系统配置」的页签栏右侧统一提供「保存更改」，也可按 `Ctrl+S`。两种入口都执行当前页签 ViewModel 的 `SaveCommand`。硬件配置保存当前选中的设备，数据配置保存连接列表，测试设置和数据存储分别保存各自的配置。新增可保存的页签时，在对应 ViewModel 提供 `SaveCommand` 及其可执行条件。

「系统配置 → 测试设置」管理整机的测试结束方式、报警阈值、字符识别、Chip 视觉判定和 NPLC 换算参数。配置由 `MachineTestSettingsStore` 写入 `%LOCALAPPDATA%\Pss\Storage\MachineTestSettings.json`，切换或复制测试计划时继续使用同一份机台配置。选择按 Chip 数量结束时，颗数沿用计划内的 `ChipsPerBar`。

生产、启动预检与编辑器试运行在启动时读取已保存的机台设置，生产记录同时保留本次使用的值。增减设置时同步维护 `MachineTestSettings`、同名视图和 ViewModel、中英文资源及字段校验。Action 接入见[运行参数接入说明](../BarChip.Flow/运行参数接入说明.md#读取机台测试设置)。

「系统配置 → 数据存储」使用与测试设置共用样式的 `ContainerFrame` 卡片配置本机存储路径和可启用的服务器路径。卡片高度随字段和校验提示变化。路径可以直接输入或通过目录选择窗口填写，支持盘符路径和 UNC 共享目录。本机默认使用「文档\PSS BAR\Reports」，服务器默认关闭，关闭后保留已填路径。

`DataStorageSettingsStore` 将设置独立写入 `%LOCALAPPDATA%\Pss\Storage\DataStorageSettings.json`，所有型号共用该设置。每次生产 CSV 导出读取已保存的路径，本机保存成功后才复制到已启用的服务器目录。服务器复制失败时，生产页提示本机保存位置并记录异常。新增自动文件输出时，通过同一存储服务取得已保存的路径。

「发散角测试条件」位于「光谱测试条件」之后，按当前工位编辑扫描角度、峰值功率比例、移动平均点数及远场加电时序。时序复用 `LivTimingMode`。勾选 `Ith+` 后，LD 加电电流按阈值电流加上所填偏移解释。切换时序或暂停使用 EA 电压、SOA 电流时保留已填值。功率检测档位读取与「LD 加电条件 → 功率档位」相同的源表目录，两页各自保存选择。更换该源表后需重新选择档位。

参数保存在 `StationTestSettings.DivergenceCondition`，支持按模块复制计划。扩展字段时同步维护 `DivergenceCondition`、同名 ViewModel 与视图，以及中英文资源。字段提示、保存和运行快照共用模型校验。后续接入发散角采集 Action 时，从 `OperationRunData.Settings.DivergenceCondition` 读取本次工位的条件。

测试条件页的 LD 预览显示当前工位草稿中的电流扫描与时序波形。`TestConditionView.xaml` 用 `Popup` 在 LD 卡片下方显示预览，浮层宽度随卡片变化，打开时不参与参数区布局。点击参数输入框时浮层保持打开，再次点击预览按钮可收起。页面隐藏时暂时隐藏浮层，返回时恢复按钮选中的预览状态。窗口移动和页面滚动时，由视图代码重新定位浮层。维护波形内容时修改 `LivParameterPreview`。

「测试条件」页的独立卡片「EA 偏置条件」最多配置五行，供业务采集逻辑读取。固定偏置要求有效的电压值，允许 `0 V`。切换到悬空或停用行会保留已填电压。

EA 偏置列表只读。单击数据行只选中，操作列的编辑按钮和「添加扫描」通过 `HomePage` 对话框宿主居中打开同一表单。编辑使用独立草稿，确认后写入当前工位，取消或按 Esc 时丢弃草稿。已保存和新建的行都可以排序，当前行的位置决定上下移按钮能否点击。删除使用独立的行内按钮。

`TestConditionViewModel` 编辑当前工位的 `LivCondition.EaScans`，列表顺序随工位保存和复制。保存和运行快照都检查启用偏置行的电压，字段错误在对应输入框旁显示。

在同一工位下用不同条件测量时，在流程中添加对应的 LIV 节点并为节点命名。每颗 Chip 到达一个启用的 LIV 节点时扫描一次，实际执行由流程连线和分支决定。分档与合格页面在只有一个启用的 LIV 节点时直接显示 Ith，有多个时按节点名展开。CSV 模板和生产记录可按节点选列。结果、判定和列设置使用节点 ID，节点改名或移动后仍指向原节点。删除节点或停用节点后，应检查引用它的规则和列。结果写入和读取见 [运行参数接入说明](../BarChip.Flow/运行参数接入说明.md)。

光谱测试点按索引平铺在同一张表中，显示名称、条件、带单位及 Ith 的取值和补偿参数。操作列提供编辑和删除，单击行只选中。新增按钮和编辑操作使用 `HomePage` 对话框宿主居中显示编辑表单。新增和已有点都使用独立草稿，确认后写入当前工位，取消或按 Esc 时丢弃。新增点初始为指定电流，在编辑表单中可以切换为指定功率。表单复用计量点模板。补偿系数 `k` 与偏移 `b` 保存在各点的 `ConditionBaseItem.Compensation`，默认值为 `1` 和 `0`。

光谱点使用 `SpectralPointCondition`，继承通用单值点。中心波长、Span 范围、EA 电压、分辨率和灵敏度各自记录启用状态，关闭后仍保留输入。分辨率预填 0.1 nm，灵敏度模式预填 NHLD，MS9740 使用的视频带宽预填 1000 Hz。分辨率与灵敏度初始关闭。只有一台已识别的光谱仪绑定到工位时，编辑器按型号显示灵敏度模式或视频带宽。设备未确定时可分别预设两种值。切换指定电流和指定功率时保留点的这些设置、点 ID 和补偿。通用字段复用 `Resources/Templates/Metering.xaml`，分辨率和灵敏度由 `SpectralPointEditorDialogViewModel` 提供给光谱点编辑弹窗。接入实际采集时由光谱 Action 读取当前点配置。

光谱使用可留空号的固定索引。输入索引后按 Enter 或离开字段生效，目标索引已占用时，原占用点从配置集合移除，正在编辑的点保留 `PointId`、名称和补偿并占用该索引。添加通常取当前最大索引加一。默认名称为 `Osa0`、`Osa1` 等，由通用计量编辑器选择未占用的名称，和索引分别维护。切换指定电流或指定功率沿用计量点的类型转换，新条件保留同一个点的公共属性。

添加和编辑都在 `MeteringPointEditorFields` 中修改独立草稿，点击「确定」后才写入当前工位的测试点集合，并处理重复索引。取消或按 Esc 会丢弃草稿。已有点确认编辑时保留原 `PointId`，改索引后由新点替换目标索引上的旧点。对话框固定居中，内容超出可用高度时在表单内滚动。

光谱页面按光谱仪工作参数、OSA 加电时序条件、测试点条件排列。工作参数可设置测试开关、DFB 或 FP 分析模式、中心波长，以及分别启用 Span、谱宽衰减和 MASK。分辨率与灵敏度在测试点的新增或编辑弹窗配置。加电时序支持连续和脉冲模式，时间以微秒保存。关闭可选项或切换时序模式时，输入值仍随配置保存，重新启用即可继续使用。

`StationCondition.SpectralCondition` 统一保存工作参数、加电时序和测试点。`SpectralConditionViewModel.Parameters` 直接提供当前工位的光谱条件，`SpectralMetering` 通过共享 `MeteringGroupViewModel` 编辑该条件的测试点。保存通过当前型号的工位配置完成，运行时通过 `StationTestSettings.Capture()` 取得快照，Action 从 `data.Settings.SpectralCondition` 读取参数。扩展光谱仪工作参数时在 `SpectralCondition` 添加属性，在页面的 `Parameters` 下添加绑定，并更新中英文资源。光谱结果量包含中心波长、峰值功率与边模抑制比，各指标如何使用点级补偿由结果写入逻辑定义。

新工位的 SOA 定点、光谱测试点和波长差规则从空列表开始。第一个 SOA 定点由「添加定点」创建，输出编号为 `Po1 / Vf1 / Im1`。SOA 和 IRVR 定点、光谱测试点和波长差规则的表格高度均为 230 DIP，超出后在表内滚动。已有工位按保存的配置加载。空表格复用共享空态插图。

「波长差规则」随当前工位的光谱条件保存，可添加多条。被减点和减数点的选项来自当前工位的 `SpectralMetering.Points`，界面显示测试点名称，配置保存 `PointId`。测试点改名或更改索引后，规则仍引用原点位。点击删除按钮移除被引用的点前会确认。引用的点被移除后，启用规则需要补选点位才能保存或运行。规则名称须在工位内唯一，比较时忽略大小写和首尾空格。

页面编辑条件。运行时由流程中的「波长差计算」填充当前 Chip 的 `ResultItem.WavelengthDifferences`，后续 Action 可通过 `GetWavelengthDifference` 取值。该集合当前未启用结果目录声明。维护规则字段时同步检查 `WavelengthDifferenceRule`、`WavelengthDifferenceRuleViewModel` 和中英文资源。取值示例见[流程说明](../BarChip.Flow/README.md#波长差计算)。

分档页的通知分为测量点来源和档位配置：`PointSourceObserver` 监听配置点集合及其属性；`ClassificationViewModel.OnConfigurationChanged` 监听档位名称、颜色，通过 `Edited()` 重新校验并发布工位配置变更。重构测量点监听时应保留档位订阅，切换工位时成对解绑，避免校验提示不更新或旧工位触发刷新。

设计时数据上下文使用实际 ViewModel 类型及 `IsDesignTimeCreatable=False`。这提供绑定类型提示，不自动建立硬件连接或读取正式配置。XAML 元素、属性分行，业务资源组织见 [资源说明](Resources/README.md)。

## 国际化与长文本

首页、测试参数、工位、硬件、流程、图表、CSV、账号和权限界面统一沿用 `BarChip.Language` 的中英文资源。静态文案使用 `DynamicResource`，绑定格式使用 `loc:Format`，固定选项使用 `loc:Display` 或共享选项模板。详细维护规则见 [Language 说明](../BarChip.Language/README.md)。

硬件、校准、流程、曲线和判定页面只展示操作所需的信息。驱动实现情况、程序集加载和原始异常等技术细节保存在代码、维护文档或应用日志文件中。配置校验应说明受影响的对象和处理办法，模拟采集应明确标识。

切换语言时，标注的计算属性、图形说明和固定选项立即刷新。菜单、筛选、图表模式和权限判断仍使用稳定键或原始值。CSV 编辑器只刷新显示集合，不走模板修改命令；保留自定义表头、用户名称、选中项和撤销记录。预览中的导出内容仍体现实际模板，不作为普通界面文案翻译。

脚本编辑器从宿主接收同一套 Language 资源中的提示和补全说明，不维护第二份翻译表。语言消息不会重置脚本、光标和撤销栈；修改 `FlowEditorWeb` 源码后要重新构建并同步 `dist`。

文本复用 `TextLayout` 的省略号与全文悬浮提示。按钮、页签和水平排列的标签限制最大宽度；固定标签列与输入区域保留各自空间，不随着英文长度横向撑开。多行说明仅在确有必要的区域显式换行。

回归验证使用仓库外的临时 WPF 程序：检查资源键与占位符配对、语言往返切换、页面加载及有限宽度布局、主题切换、固定选项和编辑状态不变。验证结束删除临时目录，不在仓库新增测试项目；实机设备运行另行验证。

## 专题文档与验证

- [字段接入实例](../PROJECT_GUIDE.md#10-新增字段与测量点)对应结果属性在模板、分档和合格性判断的实际目录入口。
- [日志查询使用说明](日志查询使用说明.md)介绍独立主导航、权限配置、异常排查、生产追溯、导入及 CSV 导出。
- [计量点工作台](计量点工作台说明.md)：分类、无分页表格与详情编辑，行内增删改名、零起始索引和顺序维护。
- [IRVR 测试条件](IRVR测试条件说明.md)说明双扫描配置、定点列表和型号保存。
- [SOA 测试条件](SOA测试条件说明.md)说明扫描预览、行内编辑、工位保存和量程来源。
- [ViewModel 目录整理](ViewModel目录整理说明.md)：职责判断、类型去向、命名及 XAML 引用维护。
- [测试计划配置](测试型号配置说明.md)：单文件计划存储、文件名列表、按需读取、复制依赖及切换成功提示；[HTML 原型](Prototype/TestModels/README.md) 保留为设计参考。
- [启动预检与 Action 开发](总流程控制说明.md)说明保存、预检执行及 Action 开发。[HTML 原型](Prototype/ProductionPreflight/README.md)可离线演练连线。
- [EA 动态测点原型](Prototype/EaPoints/README.md) 演示可扩展定点、曲线查值、计算依赖和结果预览。
- [综合技术说明](../PROJECT_GUIDE.md)：曲线、流程、模板、档位、快照和稳定标识。
- [新增图表类型](新增图表类型接入说明.md)、[硬件配置](硬件配置说明.md)、[系统校准](系统校准页面说明.md)。
- [数据库配置](数据库配置说明.md)：连接列表与四库添加、必填星号和数据注解 ErrorTemplate、JSON 导入、原子保存备份及权限规则。
- [合格与分档接入](合格条件与分档Action接入说明.md)、[指标来源扩展](分档扩展与集合来源接入说明.md)。
- [测量集合声明式接入方案](测量集合声明式接入方案.md)：已实现的来源发现、通用写入、判断、CSV 和固定载荷存储机制。
- [CSV 文件模板](../FileOperation/Csv/DOCUMENT_TEMPLATE.md)。
- [模板字段与数据填充](模板字段与数据填充说明.md)介绍三栏工作台、字段拖放、逐列取值和表头配置、模拟预览及版本 7 模板维护。[HTML 原型](Prototype/CsvTemplate/README.md)可直接打开对照。

从根目录执行 `dotnet build BarChip.View/BarChip.View.csproj`；界面修改后在开发环境中人工检查绑定、交互、主题和语言。脚本网页改动才需要进入 `FlowEditorWeb` 执行 `npm ci`、`npm run build`。

### 登录密码输入与规则

登录页复用 AccountPasswordBox，保留锁图标，右侧眼睛按钮切换明文与掩码，通过双向绑定同步密码。修改密码只要求至少一个非空白字符，不限制长度或组合，允许与原密码相同；仍需验证原密码及两次新密码一致。用户管理创建凭据也使用非空白校验。维护时同步调整 AccountDialogViewModel、界面提示和 PasswordCredential。

### 统一提示与确认

所有 Growl 通知和确认固定使用 `HomePage` Token。主窗口的统一宿主位于 `DialogContainer` 外层，确保用户与角色等弹窗打开时仍可点击提示；页面不再注册独立宿主。登录阶段由登录窗口承载同一 Token，`BarChip.Share.Uc.GrowlHost` 在 Loaded / Unloaded 时交接注册，主窗口隐藏时不抢占登录提示。

数据库重新读取、导入覆盖草稿、删除连接和撤销修改统一调用 `PermissionConfirmation.ConfirmAsync`。等待期间禁止编辑，取消时保留输入；离页或账号变化时取消待确认操作并关闭添加对话框。确认帮助类仅移除当前提示，不能用 `Growl.Clear("HomePage")` 清空其它通知或确认。原生文件选择器继续用于选择 JSON 文件。

## EA 测点条件

EA 条件页按工位管理扫描、共用采集条件和测点。左列上下排列 EA 扫描条件和共用采集条件，字段行使用统一间距，高度不足时滚动左列。类型筛选和「添加」位于测点列表顶部。选中测点时，独立的属性栏在表格右侧，顶边与列表卡片对齐。选定测点类型后直接添加。详情编辑同步进入当前工位配置，字段有误时统一保存会拦截。点击页面右上角「保存全部」写入配置。选中点后在详情修改索引可直接移动，行末提供删除和按当前分类相邻可见点移动的操作。索引从 0 开始，代表工位全表顺序。

`EaCondition.Points` 保存有序的 `EaPointCondition`。定点只配置电压，反查允许选择扫描首个、末个或唯一交点，新增反查点默认要求唯一。消光比、扣除杂光和相对衰减通过稳定的 `PointId` 引用前光功率点。改名和排序保留身份，被引用的功率点须先解除引用才可删除或更换类型。分类筛选无结果时显示共享空态插图。引用字段无候选项时提示在实测定点中添加前光功率点。

点位类型和编辑字段在 `ViewModels/EaPointEditor.cs`，列表命令在 `ViewModels/EaPointListViewModel.cs`，界面复用计量点表格和行操作样式。EaRs、EaDex 可保存电压并显示「待接入」，配置模型始终将两类点保存为停用。接入实测时先确认公式、采样条件和结果单位，再登记测量结果及分档来源。当前 `builtin.ea` 仍是待实现的采集入口。
