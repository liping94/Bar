# OperationView 首页

入口是 `BarChip.View.Views.OperationView`，沿用 Prism 导航、`BindableBase`、CommunityToolkit `[RelayCommand]` 和项目语义画刷。页面不包含演示工位或模拟测量数据。截图中的工位、曲线属于自动化测试夹具。

## 配置与操作

- 工位直接读取 `ProcessCondition.StationConditions`，按集合顺序排列，以 `StationCondition.Id` 关联。修改配置后刷新；运行中的流程使用独立快照。
- 公共参数保存在 `ProcessCondition.OperationCondition`，旧参数文件使用默认值。运行设置使用 HandyControl 模态弹窗编辑独立草稿；取消不修改配置，保存失败保留草稿并在弹窗内提示。仅列数、孔数或 Chip 数改变才生成新盒；无变化保存保留当前 Bar、选择和进度，换盒也保留会话内的历史记录。运行中可只读查看设置。
- 孔位对应 Bar，每根 Bar 含批次统一数量的 Chip。支持 `1,3,8-12`、单击、框选、Ctrl 累加、Alt 移除、全选与清空。“选择”取消后点击只查看 Bar。框选按列编号，选择与历史查看分离。
- **依次测试**：每根 Bar 在当前工位完成所有 Chip，再按配置顺序进入下一工位。每个工位的流程互斥，多根 Bar 可处于不同工位。首页只编排逻辑测试，不控制机械搬运或缓存。
- **独立测试**：选择 Bar 后指定工位并“分配”，工位只执行自己的流程；测完该工位即完成。单工位控制相互独立，顶部控制作用于全部正在运行的工位。
- 每根 Bar 在每个所需工位执行一次开始处理、逐颗 Chip 的流程主体及一次正常结束处理。停止、异常不补执行结束处理；未开始的 Bar 保持待测。
- 运行及暂停期间锁定公共参数和选择范围，仍可浏览曲线。暂停为现有流程引擎的协作式暂停，当前设备调用按驱动支持的取消行为结束。

## ScottPlot 与测量接入

使用 `ScottPlot.WPF 5.0.55`。`OperationChartViewModel` 只持有曲线数据；`Uc.OperationPlot` 用依赖属性接收数据并管理 WPF 控件、坐标轴及主题。业务 ViewModel 不引用 ScottPlot 控件或 Plot。

无数据时保留每个配置点的标题、设定值和“暂无数据”，不创建 `WpfPlot`。图表按两张一行组织为 `OperationChartRow`，通过回收式 `VirtualizingStackPanel` 展示，外部不再嵌套 ScrollViewer。收到有效数据且进入可见区域才创建图表；回收或隐藏时清理曲线、释放 Plot 并解除滚动事件。数据、坐标标题及主题变化合并为一次 Dispatcher 绘制，重新显示时读取 ViewModel 中的最新数据。

每个工位的 `SpectralCondition.ConditionItems` 配置项对应一张光谱图。运行到 `builtin.osa` 节点时，对当前 Chip 按配置逐点调用；配置点通过集合位置建立独立键，显示名称或 Index 重复不会串图。LIV 节点对应一张双坐标轴曲线图。2–4 个工位可以固定对比，光谱对比保留各工位的所有配置点。

Action / 脚本的数据契约位于 `BarChip.Flow.OperationRunData`：

```csharp
var data = context.GetData<OperationRunData>();
// data.StationId、BarId、SlotNumber、ChipNumber 标识当前测试对象。
// 光谱节点每次调用的 data.SpectralPoint 是当前配置点快照，包含设定值和 Ith 标志。
data.RecordSpectrum(wavelength, intensity);
data.SetVerdict(passed);
// LIV 节点使用 data.RecordLiv(current, power, voltage)。
// 可选标量：data.Power、data.Voltage、data.Wavelength。
```

曲线采用数组快照，完成的记录不会被后续测试覆盖。判定未上报时显示“未判定”，不计入 OK/NG 良率。一个 Chip 完成全部所需工位后只统计一次；任一工位 NG 则综合判为 NG。结果表每行仍代表一次 Chip × 工位记录。结果显示最近 200 条匹配记录，CSV 导出全部匹配记录；日志保留最近 500 条。

**现有 LIV/OSA Action 尚未实现扫描算法及测量结果回填。** 首页不会生成假曲线；测量节点没有返回曲线时报告失败。真实扫描、判定算法和设备搬运需由对应 Action/设备驱动实现，继续使用现有设备租用机制。温度页和温度采集接口目前也为空，首页未编造温度读数。

本次记录保存在页面运行会话内，可导出 CSV；尚未增加数据库持久化或进程重启恢复。

## 布局与验收

宽屏为工位列表、曲线与结果、上料盒三列。小于 1440 DIP 时上料盒进入底部页签，可展开到工作区；底部支持拖动调整与折叠。使用深浅主题的背景层次区分面板。

顶部与 HTML 原型保持同一顺序：第一行是生产工作台、Bar/Chip/良率、右侧运行控制；第二行是公共批次、产品/批次/晶圆/当前登录操作员、上料盒摘要及运行设置。两行本体为 114 DIP，含中间及下方留白为 132 DIP，不含外边距；运行模式只在宿主标题栏选择。设置弹窗打开和关闭不改变工位区、曲线区和底部结果区的尺寸。

## 加载路径与诊断

- 菜单通过 `CurrentMenu` 的单一入口导航，首次选择事件不再重复请求页面；菜单不等配置读取完成才显示。
- 首页在第一次 `CompositionTarget.Rendering` 时保留静态骨架，随后在 Dispatcher 后台优先级启动初始化。配置加载任务复用；上料盒、Chip 和工位卡片数据在后台准备，再在 UI 线程批量发布。重复 Loaded 不换盒、不清结果。
- `AppContext` 只发布规范化成功的配置；失败后结束骨架并显示原因和重试命令。导航版本号丢弃离开页面后的旧加载回调，返回后重新完成尚未结束的初始化。
- `FlowRuntimeModule` 为按需模块；`MainNavigationModule` 和普通条件页不扫描 Action 目录或构造脚本服务。打开流程编辑页时加载该模块；首页仅注入 `IOperationExecutionFactory`，真正开始测试才获取执行服务。Action 仍为瞬态注册，每个节点独立实例。
- 硬件目录反序列化在后台执行，目录集合在 UI 线程发布。首页可操作状态不等待连接；已绑定设备的连接中、连接失败及原因会更新到工位设备信息。
- `OperationStartupMetrics.Snapshot()` 与 Trace 输出记录登录成功、模块就绪、视图构造、骨架首帧、配置就绪、工位/上料盒发布、首页可操作、首次曲线绘制，以及按需流程目录/脚本/执行服务的创建阶段。计时不显示在操作界面。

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
