# OperationView 首页

> 早期页面实现和验收记录。当前生产页看[多工位图表监控](../BarChip.View/多工位图表监控说明.md)，数据保存看[生产运行与追溯](../BarChip.Flow/生产运行与追溯.md)。

入口是 `BarChip.View.Views.OperationView`，沿用 Prism 导航、`BindableBase`、CommunityToolkit `[RelayCommand]` 和项目语义画刷。页面不包含演示工位或模拟测量数据。截图中的工位、曲线属于自动化测试夹具。

## 配置与操作

- 工位直接读取 `ProcessCondition.StationConditions`，按集合顺序排列，以 `StationCondition.Id` 关联。修改配置后刷新；运行中的流程使用独立快照。
- 公共参数和料盒类型保存在 `ProcessCondition.OperationCondition`。旧参数文件的列数、每列孔数自动迁移为“默认料盒”，保留原规格和纵向、左上起点；已保存的类型和当前选择重启后恢复。
- 上料盒区域提供类型选择、“设置”和“＋”。设置浮层在工作区右侧编辑独立草稿，包含类型名称、行数、列数、有效总孔位、横向／纵向、四角起点及每根 Bar 的 Chip 数。保存并应用后更新下方孔位；取消不修改配置，保存失败保留草稿，切换失败恢复原类型。Chip 数仍是本批次统一参数，不随料盒类型单独变化。
- 行列各为 1–100，总孔位为 1–1000 且不超过行数 × 列数，Chip 数为 1–1000。默认总孔位随行列容量变化；可手动减少，未填满的位置留空且不能选择。不同类型名称不能重复。
- 切换类型，或修改行列、总孔位、方向、起点、Chip 数，会建立新盒；仅改名称及无变化保存保留当前 Bar、选择和进度。换盒保留会话内历史测试记录及 CSV 导出；运行和暂停期间锁定编辑与切换，设置可只读查看。
- 孔位对应 Bar，每根 Bar 含批次统一数量的 Chip。支持 `1,3,8-12`、单击、框选、Ctrl 累加、Alt 移除、全选与清空。“选择”取消后点击只查看 Bar。横向逐行编号、纵向逐列编号，从所选角开始，01 孔为起点；后续逻辑仍按孔号升序领取，不增加机械搬运规则。
- 配置和编号由 ViewModel 提供；视图复用 `MatrixGrid` 的排列方向、起点及填充数量。多列时在上料盒内部水平滚动，少量行保持紧凑，切换类型或重新显示时将 01 孔滚入可视范围；框选按实际孔位命中，不从矩阵坐标反推 Bar。
- **依次测试**：模式控制整根 Bar 的工位流程。按孔号领取一根 Bar，在当前工位完成开始处理、全部 Chip 和正常结束处理后，再按 `StationConditions` 的配置顺序进入下一工位；这根 Bar 完成全部工位后才领取下一根。不并行推进多根 Bar。任一工位失败停止本次队列，尚未开始的 Bar 保持待测。首页只编排逻辑测试，不控制机械搬运或缓存。
- **独立测试**：上料盒只选择一次待测孔位范围，所有工位通用，不分配 Bar，不建立 Bar 归属。例如选择 01、03 孔，工位 1、2、3 均测试 01、03 孔，各自执行本站配置的完整流程。运行进度、Chip 记录和开始／结束状态以工位 ID 隔离，一个工位完成后不等待其它工位。
- 独立模式下，中部“本站”控制仅影响当前工位；顶部“全部工位”启动各工位在公共范围内尚未开始的任务，暂停／继续／停止作用于允许操作的运行工位。一个工位运行时，其它工位仍能按同一范围启动。开始只预占本站阶段，不独占公共 Bar；已完成、已中断或故障阶段不被重复执行，未开始的本站任务可以继续启动。停止或故障保留其它工位的进度和测量记录。
- 每根 Bar 在每个所需工位执行一次开始处理、逐颗 Chip 的流程主体及一次正常结束处理。停止、异常不补执行结束处理；未开始的 Bar 保持待测。
- 两种模式在运行及暂停期间均锁定公共孔位范围、公共参数、运行模式和料盒规格，仍可浏览其它工位和历史曲线；切换查看对象不会修改待测范围。暂停为现有流程引擎的协作式暂停，当前设备调用按驱动支持的取消行为结束。

## ScottPlot 与测量接入

使用 `ScottPlot.WPF 5.0.55`。`OperationChartViewModel` 只持有曲线数据；`Uc.OperationPlot` 用依赖属性接收数据并管理 WPF 控件、坐标轴及主题。业务 ViewModel 不引用 ScottPlot 控件或 Plot。

无数据时保留每个配置点的标题、设定值和“暂无数据”，不创建 `WpfPlot`。图表按两张一行组织为 `OperationChartRow`，通过回收式 `VirtualizingStackPanel` 展示，外部不再嵌套 ScrollViewer。收到有效数据且进入可见区域才创建图表；回收或隐藏时清理曲线、释放 Plot 并解除滚动事件。数据、坐标标题及主题变化合并为一次 Dispatcher 绘制，重新显示时读取 ViewModel 中的最新数据。

每个工位的 `SpectralCondition.ConditionItems` 配置项对应一张光谱图。运行到 `builtin.osa` 节点时，对当前 Chip 按配置逐点调用；配置点通过集合位置建立独立键，显示名称或 Index 重复不会串图。LIV 节点对应一张双坐标轴曲线图。2–4 个工位可以固定对比，光谱对比保留各工位的所有配置点。

Action / 脚本的数据契约位于 `BarChip.Flow.Operation.OperationRunData`：

```csharp
var data = context.GetData<OperationRunData>();
// data.StationId、BarId、SlotNumber、ChipNumber 标识当前测试对象。
// 光谱节点每次调用的 data.SpectralPoint 是当前配置点快照，包含设定值和 Ith 标志。
data.RecordSpectrum(wavelength, intensity);
data.SetVerdict(passed);
// LIV 节点使用 data.RecordLiv(current, power, voltage)。
// 可选标量：data.Power、data.Voltage、data.Wavelength。
```

曲线采用数组快照，完成的记录不会被后续测试覆盖。判定未上报时显示“未判定”，不计入 OK/NG 良率。依次模式的 Chip 完成全部所需工位后只统计一次，任一工位 NG 则综合判为 NG。独立模式显示当前工位的完成 Bar、Chip 和良率，标题标为“本站”；本站完成不等待其它工位，也不使用其它工位的记录判定本站结果。结果表每行仍代表一次 Chip × 工位记录，切换详情不改变结果表的筛选。结果显示最近 200 条匹配记录，CSV 导出全部匹配记录；日志保留最近 500 条。

**现有 LIV/OSA Action 尚未实现扫描算法及测量结果回填。** 首页不会生成假曲线；测量节点没有返回曲线时报告失败。真实扫描、判定算法和设备搬运需由对应 Action/设备驱动实现，继续使用现有设备租用机制。温度页和温度采集接口目前也为空，首页未编造温度读数。

本次记录保存在页面运行会话内，可导出 CSV；尚未增加数据库持久化或进程重启恢复。

## 布局与验收

宽屏为工位列表、曲线与结果、上料盒三列。小于 1440 DIP 时上料盒进入底部页签，可展开到工作区；底部支持拖动调整与折叠。使用深浅主题的背景层次区分面板。

顶部左侧显示 Bar/Chip/良率，移除“生产工作台”标题；测试型号和模式从宿主标题栏移入首页，右侧保留运行控制。窄屏时选择区与控制区上下排列，公共批次栏仍在下一行。顶部至批次栏底部为 122 DIP（宽屏）或 132 DIP（窄屏），不含外边距。产品、批次、晶圆与右侧孔号输入一样使用输入底色区分区域，不使用描边或聚焦强调色。原“运行设置”和规格摘要已移入上料盒，设置浮层打开和关闭不改变工作区尺寸。

测试型号恢复为项目 `ToggleDefault` 样式派生的 ToggleButton，保留选中、取消及键盘操作，选中时保持原底色与文字颜色，不显示描边。原控件未绑定型号配置或选择命令，仍以“—”显示未配置状态。模式绑定现有 `OperationCondition.Mode`，运行时锁定；输入、箭头、下拉候选项均跟随页面深浅主题，展开时不增加描边或蓝紫底色。右侧运行按钮固定为“开始／暂停／继续／停止”，使用相同固定宽度；作用范围保留在固定宽度的提示区，切换模式不移动按钮。

左侧工位只保留名称搜索，移除状态筛选。卡片显示名称、状态、曲线对比入口和常驻进度条；待机显示空轨道，有任务时显示孔位／Bar、Chip 完成数，进度条随当前 Bar 的 Chip 完成比例推进。不再重复显示累计数和良率。独立模式的“待测 N 根 Bar”来自公共范围内本站的未开始任务，悬停可查看孔位清单；中部同时显示公共范围和本站待测数，依次模式则显示配置的工位顺序。独立模式上料盒标题标注正在查看的工位，槽位状态和 Chip 网格随查看工位切换，勾选保持共用；依次模式运行时显示当前工位和阶段序号。

中间详情移除页签上方整行重复标题与状态，Bar 编号只保留在 Bar / Chip 页签内容中。Chip 网格最大可视高度从 85 DIP 增至 120 DIP，大量 Chip 时仍可滚动；图表继续按可见区域虚拟化。骨架同步移除标题占位。

点击良率，在左上角显示半透明浮层，可按时间范围查询正式或模拟生产统计，并切换环形图／柱状图。点击外侧、关闭按钮或按 Escape 收起，离开页面也关闭。`OperationViewModel.RangeSummary` 提供所选范围内的 Bar 数、Chip 总数、OK / NG 和未判定数量，统计不随结果表筛选变化。环形图使用 HandyControl `CircleProgressBar` 的矢量圆弧，绑定 `ProductionSummary.YieldPercent`，绿色表示 OK，红色轨道表示 NG；共享样式 `OperationYieldRing` 统一尺寸、厚度及主题颜色。`OperationYieldPlot` 仅负责柱状图的 ScottPlot 生命周期和绘制；切回环形图、无判定数据或浮层关闭时释放实例，数据和主题变更合并绘制。

测试参数页的设备摘要紧凑靠右，设备名称过长时截断并保留提示，未绑定设备不占位。流程配置页移除重复标题、常驻说明横条和试运行“真实设备”徽标；连接校验及错误状态仍在画布下方显示。

## 加载路径与诊断

- 菜单通过 `CurrentMenu` 的单一入口导航，首次选择事件不再重复请求页面；菜单不等配置读取完成才显示。
- 首页在第一次 `CompositionTarget.Rendering` 时显示骨架屏，系统允许界面动画时播放主题适配的流光效果；随后在 Dispatcher 后台优先级启动初始化。配置加载任务复用；上料盒、Chip 和工位卡片数据在后台准备，再在 UI 线程批量发布。重复 Loaded 不换盒、不清结果。
- `AppContext` 只发布规范化成功的配置；失败后结束骨架并显示原因和重试命令。导航版本号丢弃离开页面后的旧加载回调，返回后重新完成尚未结束的初始化。
- `FlowRuntimeModule` 为按需模块；`MainNavigationModule` 和普通条件页不扫描 Action 目录或构造脚本服务。打开流程编辑页时加载该模块；首页仅注入 `IOperationExecutionFactory`，真正开始测试才获取执行服务。Action 仍为瞬态注册，每个节点独立实例。
- 硬件目录反序列化在后台执行，目录集合在 UI 线程发布。首页可操作状态不等待连接；已绑定设备的连接中、连接失败及原因会更新到工位设备信息。
- 当天良率在工作区可操作后异步刷新，数据到达前显示 “—”。首页恢复计划时复用同一份 JSON 加载参数和工位曲线库。
- 首页图表首绘在工作区首帧之后调度，空图仍绘制坐标轴。工作区首帧通过继承属性恢复已打开页面上图表的优先绘制，缓存的图表表面和独立放大弹窗沿用原流程。
- `OperationStartupMetrics.Snapshot()` 与 Trace 输出记录登录成功、模块就绪、视图构造、骨架首帧、配置就绪、工位/上料盒发布、首页可操作、工作区首帧、当天统计发布、首次曲线绘制，以及按需流程目录/脚本/执行服务的创建阶段。计时不显示在操作界面。

测量记录及边界见 [首页加载验收](operation-dashboard-startup.md)。

```powershell
dotnet build BarChip.App/BarChip.App.csproj -c Release
dotnet build BarChip.View.Tests/BarChip.View.Tests.csproj -c Release
$env:BAR_FLOW_PREVIEW_DIR = 'D:/git/Bar/docs/previews/operation'
dotnet BarChip.View.Tests/bin/Release/net6.0-windows/BarChip.View.Tests.dll --filter Operation
dotnet BarChip.View.Tests/bin/Release/net6.0-windows/BarChip.View.Tests.dll --filter Navigation
dotnet BarChip.View.Tests/bin/Release/net6.0-windows/BarChip.View.Tests.dll --filter FlowBoundary
```

自动化检查覆盖 0、1、2、8、32、100 个工位、配置重排、光谱图数量与逐点调用次数、两种模式、Bar/Chip 统计、独立暂停/停止、开始结束边界、缺失测量数据、CSV 筛选、历史保留、实际 WPF 孔位命中、Ctrl/Alt、曲线对比、深浅主题、底部折叠与 1920×1080、1366×768、1200×680 布局和绑定。

加载专项还覆盖 0/8/32/100 工位 × 0/4/32 光谱点、慢配置、失败重试、初始化时离开并返回、设备连接阻塞与超时、空数据零 ScottPlot 实例、延迟流程模块和瞬态 Action、32 张图表滚动回收、隐藏后恢复及同一帧绘制合并；设置测试覆盖登录操作员、草稿取消、无变更保存、文件占用失败回滚、1000 Chip 换盒及弹窗前后工作区边界相等。

截图输出在 `docs/previews/operation/`，由真实 WPF 控件渲染，使用测试数据，不代表设备实测。

### 2026-10-22 界面修订验证

- Release 应用构建成功；Operation 9/9、Theme 5/5、Navigation 3/3、StationHardwareSummary 1/1、FlowRunView 1/1、FlowTools 1/1 通过。
- 新增良率检查覆盖空数据、实际流程产出后的 Chip 去重、结果筛选不改变良率、两种图形切换、关闭释放、离开页面关闭及深浅主题；布局覆盖 1920×1080、1366×768、1200×680，另检查 960 DIP 内容宽度下的顶部控件不重叠。
- 三设备摘要及流程页在三个目标尺寸下检查，取消常驻说明后仍保留实际校验反馈和试运行日志。
- 额外执行的 `MotionHardwareView` 在未修改的 `HardwareView.xaml` 设备数量徽标处未通过浅色对比度断言（4.09:1，要求 4.5:1），发生在工位摘要检查之前；不计入以上通过项。
- 截图：[首页](previews/operation/operation-wpf-1920.png)、[环形良率](previews/operation/operation-yield-donut-dark.png)、[浅色柱状良率](previews/operation/operation-yield-bars-Light.png)、[参数与流程页](previews/operation/station-flow-compact-1920.png)。

### 运行栏与工位卡片修订

- Release 应用及测试项目构建成功；本轮首页 9 项检查通过。布局检查中的名称搜索会清除当前选择，测试恢复选中工位后单独重跑通过。
- 实际 WPF 检查覆盖 1920、1366、1200、960 DIP 下反复切换两种现有模式：四个运行按钮文字、边界及型号控件位置保持不变。
- 测试型号通过 UI Automation 验证选中与取消；名称搜索、实际流程结束后的 Chip 进度及曲线对比检查通过。
- 更新截图：[紧凑首页](previews/operation/operation-wpf-1920.png)、[1200 DIP](previews/operation/operation-wpf-1200.png)、[型号选中（深色）](previews/operation/operation-model-selected-Dark.png)、[型号选中（浅色）](previews/operation/operation-model-selected-Light.png)。本轮没有变更运行模式或执行调度。

### 进度条与无边框控件修订

- 工位进度条恢复为常驻显示，待机卡片高 57 DIP，有任务时约 79 DIP。实际 WPF 检查覆盖待机空轨道及完成后 100% 的进度绑定。
- 顶部输入、型号与模式使用 `ControlBrush` 中性底色，与孔号输入统一；聚焦、选中或展开均不显示描边，型号选中不改文字和背景色。浅色主题下输入底色与面板区分。
- 移除详情页签上方重复标题行，Chip 可视高度增至 120 DIP。1920×1080、1366×768、1200×680 下 60 颗 Chip 均完整显示；更新 [Bar 详情](previews/operation/operation-wpf-bar.png) 与 [1200 DIP Bar 详情](previews/operation/operation-wpf-bar-1200.png) 截图。
- Release 构建通过；首页实际布局、良率与主题、骨架加载、图表虚拟化四项检查通过。

### 料盒类型与排列设置

- 右侧新增料盒类型下拉框、设置和新增入口，顶部不再保留“运行设置”。设置使用页面内的草稿浮层，继续沿用 Prism / BindableBase / RelayCommand，不向业务 ViewModel 引入控件实例。
- 覆盖四角 × 横纵的 8 种实际 WPF 孔位排列、点击与 Ctrl/Alt 框选、部分容量及空位置、重复孔号、无效总数、重复名称、仅改名不换盒、保存和切换失败回滚、配置重启恢复、历史测试记录保留、运行与暂停锁定。
- 40 行 × 8 列的右下起点检查确认 01 孔自动滚入视口。1920×1080、1366×768、1200×680 检查设置浮层不移动工作区，窄屏恢复宽屏时仅保留右侧上料盒。
- 截图：[料盒区域](previews/operation/operation-magazine-1920.png)、[新增料盒](previews/operation/operation-magazine-editor.png)、[料盒设置](previews/operation/operation-magazine-settings-1920.png)、[浅色设置](previews/operation/operation-magazine-settings-light.png)、[窄屏](previews/operation/operation-magazine-1200.png)。
- 工位迁移旧测试曾要求发布校验失败的配置，与现有 `AppContext` 的“先校验、再发布”实现不符。本轮改为同时验证不发布无效配置、不覆盖原文件；生产初始化逻辑保持原约定。

### 整根 Bar 的工位流程控制

- 修正依次模式的多 Bar 并发推进，改为一根 Bar 完成全部工位后才开始下一根；配置顺序决定工位顺序，各工位仍使用自身配置的完整流程和光谱点。
- 独立模式使用所有工位共用的孔位选择范围，移除分配入口、命令及归属字段。仅工位阶段独立，不能将公共 Bar 作为排它任务领取；记录以 Bar／Chip／工位组合关联。
- 保留固定文字和宽度的四个运行按钮；显示整线流程／全部工位／本站的控制范围、公共孔位数和本站待测数。上料盒、Chip 与良率按查看工位投影，切换工位不修改选择，也不改变运行。
- 新增检查验证多个工位执行相同范围、后启动工位不被先启动工位阻止、暂停／停止／故障隔离、初始化期间停止不清除其它工位任务、本站统计与历史曲线隔离、已完成阶段不重复执行及范围外孔位不运行。实际 WPF 检查覆盖 1920×1080、1366×768、1200×680，无分配入口，控制按钮不随模式移动。
- 本轮 Release 应用及测试项目构建通过，首页检查 12/12 通过。良率主题测试改为在独立模式实际生成本站记录后检查图表，另验证切换模式不将依次模式历史混入本站统计。
- 截图：[依次测试](previews/operation/operation-sequential-1920.png)、[独立测试](previews/operation/operation-independent-1920.png)、[独立测试窄屏](previews/operation/operation-independent-1200.png)。曲线来自测试流程夹具，未连接真实设备。
