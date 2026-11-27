# 首页顶部及加载验收（2026-10-22）

> 历史验收记录。当前启动与按需加载入口见[应用说明](../BarChip.App/README.md)和 [View 模块说明](../BarChip.View/README.md)。

入口：`BarChip.View.Views.OperationView`。视觉基准：`prototypes/operation-dashboard.html`。

## 交付

- 顶部顺序恢复为“标题 / 统计 / 控制”和“公共批次 / 操作员 / 上料盒 / 运行设置”。两行本体 114 DIP，含行间及下方留白 132 DIP；移除重复的模式下拉框和占据工作区的展开设置行。
- 设置使用项目现有 HandyControl Dialog 和独立 ViewModel 草稿；无变化保存不会换盒，取消和保存失败不污染运行状态。自动化比较弹窗前后工作区 Rect，完全相等。
- 先显示骨架屏，系统允许界面动画时播放主题适配的流光效果；配置和数据准备完成后批量发布。失败可重试，离开页面后的旧回调不发布数据。首页只注入执行工厂，流程目录、脚本服务和执行服务按需加载。
- 配置点仍逐一对应光谱卡片。空图不创建 ScottPlot；两列虚拟化、滚动回收、隐藏释放和同帧绘制合并均已验证。
- 沿用 Prism、BindableBase、RelayCommand 和现有主题资源；没有变更测量数据契约及两种测试模式。

## 同机计时

使用 Release 构建、无调试器，分别启动 3 个独立测试进程。配置为 8 工位、每站 4 个光谱点、34 个孔位、每根 24 Chip、空测试数据。

计时从模拟登录成功边界开始，经 `HomePageViewModel.LoadedCommand → MainNavigationModule → Prism RequestNavigate → OperationView`，包含原生测试窗口首次显示。使用真实容器、模块、ViewModel、XAML、磁盘配置读取和 WPF 渲染事件；没有连接实际设备，也没有使用操作员的参数文件。独立进程首次进入称为冷进入，未清理系统磁盘缓存；不包含密码认证和应用进程启动前段。

UI 响应间隔用 10 ms DispatcherTimer 观测，包含消息调度和机器负载的影响，是本机验收采样，不是方法级 CPU profiler。

| 指标 | 修改前 3 次（ms） | 修改后 3 次（ms） |
|---|---|---|
| 首页首帧 | 1934.0 / 1852.0 / 1772.9 | 934.1 / 1172.8 / 1062.1 |
| 首页可操作，含首次布局 | 1962.9 / 1879.1 / 1793.1 | 1120.0 / 1458.0 / 1283.2 |
| 整段最大 UI 响应间隔 | 861.2 / 769.1 / 796.5 | 437.2 / 457.4 / 485.4 |
| 同进程停用并重新导航首页 | 151.9 / 147.6 / 293.5 | 98.9 / 144.4 / 300.1 |
| 骨架之后初始化最大 UI 响应间隔 | 未分段采集 | 58.0 / 84.2 / 80.1 |
| 首次送入曲线数据到创建并绘制首图 | 未采集 | 471.8 / 532.8 / 536.6 |
| 空数据首屏 ScottPlot 实例 | 4 / 4 / 4 | 0 / 0 / 0 |

首页可操作的中位数由 **1879.1 ms 降至 1283.2 ms，减少约 32%**；首帧中位数由 1852.0 ms 降至 1062.1 ms，提前约 43%。重复进入未重建 Bar、结果或流程服务，但耗时仍受窗口布局和机器负载影响，不据此承诺固定加速比例。

**100 ms 目标的边界：** 本轮 3 次采样中，骨架之后的新增首页初始化均低于 100 ms。整个首次窗口/Prism/WPF 创建过程仍存在约 437–485 ms 的响应间隔，未达到全链路每段都低于 100 ms；ScottPlot 第一次收到数据时也仍有原生组件初始化成本，已从空数据首屏移除。不能将分阶段结果解释为整个登录过程没有超过 100 ms 的停顿。

原始记录：[修改前](previews/operation/startup-before.txt)、[修改后及分阶段时间](previews/operation/startup-after.txt)。正式应用在登录成功时调用 `OperationStartupMetrics.Begin()`，可通过 `Snapshot()` 和 Trace 进一步采集目标机器数据。

## 检查结果

- Release 测试工程及整应用构建成功。依赖对 net6.0 的现有兼容性警告仍存在。
- 首页专项 8/8：真实 Prism 导航、零空图实例/零提前加载流程服务、按需工厂复用/瞬态 Action、骨架/慢配置/失败重试/过期回调、设置草稿与弹窗边界、虚拟图表、设备连接不阻塞、两种运行模式及实际布局。
- 导航 3/3、配置初始化任务复用 1/1、相关硬件与流程集成 8/8、开始结束处理边界 1/1。硬件组包含首页超时检查，与首页专项有一项重叠。
- 参数规模：0/8/32/100 工位与 0/4/32 光谱点的组合；1000 Chip 设置；长工位和 Bar 名称；无搜索结果及空配置。
- 交互：单工位控制、共享 Bar 顺序、独立模式隔离、停止后的记录保留、框选/Ctrl/Alt、历史查看、曲线对比、结果筛选和 CSV、深浅主题、底部展开折叠。

复测命令：

```powershell
dotnet build BarChip.View.Tests/BarChip.View.Tests.csproj -c Release
dotnet BarChip.View.Tests/bin/Release/net6.0-windows/BarChip.View.Tests.dll --filter TestOperationStartup
dotnet BarChip.View.Tests/bin/Release/net6.0-windows/BarChip.View.Tests.dll --filter Operation
dotnet BarChip.View.Tests/bin/Release/net6.0-windows/BarChip.View.Tests.dll --filter Navigation
dotnet BarChip.View.Tests/bin/Release/net6.0-windows/BarChip.View.Tests.dll --filter Initialization
dotnet BarChip.View.Tests/bin/Release/net6.0-windows/BarChip.View.Tests.dll --filter Hardware
dotnet BarChip.View.Tests/bin/Release/net6.0-windows/BarChip.View.Tests.dll --filter FlowBoundary
dotnet build BarChip.App/BarChip.App.csproj -c Release
```

## WPF 截图

截图由真实 WPF 控件生成；测量曲线来自测试夹具。

- [1920×1080](previews/operation/operation-wpf-1920.png)
- [1366×768](previews/operation/operation-wpf-1366.png)
- [1200×680](previews/operation/operation-wpf-1200.png)
- [骨架](previews/operation/operation-wpf-skeleton.png)
- [配置卡片及空数据占位](previews/operation/operation-wpf-empty.png)
- [运行设置弹窗](previews/operation/operation-wpf-settings.png)
- [曲线对比](previews/operation/operation-wpf-compare.png)
- [浅色主题](previews/operation/operation-wpf-light.png)
