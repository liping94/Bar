# 验证记录

验证环境：Windows，.NET SDK 9.0.317，WPF / .NET 6。最近验证：2026-10-22。

## Action 库显示修复：最新结果

- 列表行新增独立 `FlowLibraryButton` 样式，覆盖公共图标按钮的 30×30 固定尺寸；图标和名称按两列显示，长名称省略并保留用法提示。
- 左右抽屉只覆盖画布上方区域，不再跨越底部工具栏所在行。
- 流程相关 WPF 测试 **7/7** 通过，包含此前失败的 `TestFlowView` 与 `TestFlowTools`；`BarChip.App` 编译 **0 错误**。
- 已检查深浅主题实际控件截图：`BarChip.View.Tests/obj/flow-library-preview/flow-overlays-True-True.png` 和 `flow-icons-light.png`，图标与名称完整显示，工具栏不被抽屉遮挡。
- 本次仅运行流程相关测试；下方设备接入时的全量 **26/32** 是历史结果，其中两项画布布局失败已在此次修复并复测通过，其余业务失败未在本次重跑。

## 工位设备接入：本轮结果

| 检查 | 结果 |
| --- | --- |
| `BarChip.Hardware.Tests` | 8/8：型号注册、真实 2602B 驱动接入测试通信、实例缓存、错误处理、占用等待／取消、双设备申请、连接代次、关闭、文档示例及脚本 |
| WPF `TestStationDeviceAccess` | 通过：真实 Prism 解析、瞬态 Action、双工位快照、源表／光谱仪实例、脚本注入、JSON 字段兼容、UI 占用与断开／保存／删除保护 |
| `BarChip.Flow.Tests` | 11/11 |
| `FlowEngine.Tests` | 10/10 |
| `Instrument.Tests` | 14/14 |
| `BarChip.View.Tests` 全量 | 26/32；剩余六项见下文，设备相关测试全部通过 |
| `BarChip.App` 编译 | 0 错误，106 个现有编译／依赖警告 |
| 离线 Monaco | `node build.mjs` 成功；补全包含 `Hardware` 和 using 设备申请片段 |

设备测试使用测试通信对象和模拟光谱仪，未连接实体设备。现有 TCP 回归只连接本机测试监听器。构建、目录扫描和脚本检查不访问设备；脚本执行、异常和取消均验证释放独占权。

光谱仪生产驱动尚未提供，未注册型号在获取实例时明确报错。`SpectrometerBase` 未被当作真实驱动注册。文档中的模拟驱动只由测试项目编译。当前 Roslyn 脚本入口要求 `using (...) { ... }`，顶层 `using var` 不被接受，示例及补全已使用测试通过的形式。

本轮全量回归的六项失败：

1. `TestComposition`：应按类型复用配置。
2. `TestInvalidConfiguration`：预期 `InvalidDataException` 未抛出。
3. `TestSpectralConditions`：缺失光谱模型的默认标题与测试期望不一致。
4. `TestSpectralViewBindings`：光谱标题断言失败。
5. `TestFlowView`：Action 库按钮实际宽度未超过 100，当前模板使用公共 `ButtonDefault` 样式。
6. `TestFlowTools`：属性浮层与工具栏重叠，当前抽屉使用 `Grid.RowSpan="2"`。

前四项已在之前的基线验证中记录；后两项为当前工作区画布布局断言失败。本轮设备功能没有修改 `FlowConfigurationView.xaml`、相关画布交互或这两项测试，未将其改动混入设备接入。以下历史记录中的“7/7、27/31”不代表本轮结果。

独立构建目录：

```powershell
dotnet build BarChip.Hardware.Tests/BarChip.Hardware.Tests.csproj --no-restore -p:IntermediateOutputPath=obj/hardware-core-tests/ -o BarChip.Hardware.Tests/obj/test-build
dotnet BarChip.Hardware.Tests/obj/test-build/BarChip.Hardware.Tests.dll
dotnet build BarChip.View.Tests/BarChip.View.Tests.csproj --no-restore -p:IntermediateOutputPath=obj/hardware-view-tests/ -o BarChip.View.Tests/obj/hardware-test-build
dotnet BarChip.View.Tests/obj/hardware-test-build/BarChip.View.Tests.dll
dotnet build BarChip.App/BarChip.App.csproj --no-restore -p:IntermediateOutputPath=obj/hardware-review-app/ -o BarChip.App/obj/hardware-review-build
```

开发入口：[工位设备与流程开发指南](../docs/工位设备与流程开发指南.md)。

## 先前流程编辑器验证（历史记录）

| 检查 | 结果 |
| --- | --- |
| `BarChip.Flow.Tests` | 11/11 通过：发现、参数、图校验、示例执行、文档示例编译与执行、实例快照、脚本编译／执行／暂停／取消 |
| `FlowEngine.Tests` | 10/10 通过：并发、顺序、暂停、停止、取消和失败隔离 |
| `BarChip.View.Tests` 中流程测试 | 7/7 通过：持久化、完整工位快照、实际 Nodify 控件、连线改接、浮层与工具模式、图标与主题、实际离线 Monaco / HandyControl Dialog |
| `BarChip.View.Tests` 全量 | 27/31 通过；失败均已在基线复现，见下表 |
| `BarChip.App` 独立目录编译 | 0 错误；离线 Monaco 文件已随输出复制 |
| 本轮涉及文件的 `git diff --check` | 通过；不包含另行编辑的 `FlowScriptEditorView.xaml` |

界面测试覆盖库拖动状态及鼠标捕获清理、画布节点移动不增加数量、选中热点、四角调整尺寸及保存恢复、真实连线鼠标选择事件和高亮、节点／连线删除、底部悬浮工具栏、空白点击清理选择、移动／平移／调整大小光标。

连线改接测试在缩放和平移后的实际 Nodify 画布上，验证两端热点拖动事件、候选端口当前位置刷新、起点／终点替换、连接和未保存状态更新、改接后节点移动／尺寸变化时热点跟随。自连、已有输入／输出、方向错误及环均被拒绝；空白松手、Escape 和切换工位不会改变原连接，保存读取后恢复有效改接结果。

属性抽屉测试等待滑入／滑出动画完成，断言画布宽高、视角和缩放均保持不变，关闭时不会拦截鼠标。在属性编辑框中按 Escape 可收起抽屉并保留节点选择。底部工具栏保持居中，开关抽屉前后的工具栏位置、宽高完全相同；抽屉只覆盖工具栏上方区域，两者不重叠。已对比开关抽屉截图，并检查节点及连线热点的输入空心圆／输出实心三角样式。

本轮新增左侧库浮层与图标工具栏。覆盖左右浮层四种开关组合，确认画布铺满编辑区域，开关不标记未保存，工具栏不移动或缩窄，浮层和工具栏上的落点不能新增节点。

手形工具使用实际窗口捕获鼠标，检查节点、端口、连线和空白位置均命中平移层；按缩放换算移动距离，不改变节点、尺寸和连接。覆盖围绕鼠标缩放、Esc、丢失捕获、切换工位、离开页面，以及 UI Automation 操作手形开关与指针按钮后恢复编辑。

图标测试使用自定义路径、嵌入 PNG、无效路径、缺失和损坏图片、旧 Clock／Log 名称，检查优先级、缓存复用和非阻断回退。通过真实应用窗口切换深浅主题，检查矢量颜色、PNG 展示和节点标题对比度，并输出两种主题截图。

脚本测试在独立的临时 WebView2 配置目录中加载真实离线 Monaco，通过 HandyControl Dialog 显示 UserControl，验证尺寸调整、编译诊断标记、深浅主题、实际应用按钮返回文本及取消不提交。截图分别检查 WPF 外框与 WebView2 内容；WPF RenderTargetBitmap 本身不包含 WebView2 的 HWND 内容。未使用真实设备或正式 Param 文件。

## 基线失败

此前从基线 `6686114` 导出独立副本运行原有测试，结果为 20/24；以下四项均在加入流程编辑器前失败，本轮全量回归仍为相同四项。本次未修改相关计量和光谱业务代码。

| 测试 | 基线错误 |
| --- | --- |
| 卡片组合、配置引用、重复进入及其它配置保留 | 应按类型复用配置 |
| 缺失及重复配置、无效算法 | 预期 InvalidDataException 未抛出 |
| 光谱工位切换、参数保存恢复及删除清理 | 默认标题为“光谱测”，测试要求“光谱测试” |
| 光谱实际 WPF 模板、单值编辑及增删命令 | 同一默认标题差异导致标题断言失败 |

为避免与 Visual Studio／调试进程的默认输出和 WPF 生成缓存冲突，本轮使用独立 IntermediateOutputPath（各项目的 obj/flow-review-tests、obj/flow-review-core、obj/flow-review-app、obj/flow-review-engine）。应用输出为 `BarChip.App/obj/flow-review-build`，界面测试输出为 `BarChip.View.Tests/obj/flow-tests-build`。停止当前调试、重新生成并启动即可使用修改。
