# 验证记录

验证环境：Windows，.NET SDK 9.0.317，WPF / .NET 6。最近验证：2026-10-27。

## 文档、注释与 XAML 整理（2026-10-27）

整理 `BarChip.View/Views` 下 32 个页面的元素、属性换行与设计时上下文。业务 C# 方法、构造函数和属性补齐简洁 XML 注释，架构解释集中到各项目 README 与 [综合技术说明](../PROJECT_GUIDE.md)。设计器上下文使用 `IsDesignTimeCreatable=False`，通用宿主类型位于 `Models/DialogHostDesignModel.cs`。

| 检查 | 本次结果 |
| --- | --- |
| 解决方案构建并生成 XML 文档 | 0 错误，251 项编译与依赖警告；无 XML 注释格式或引用警告 |
| `FlowEngine.Tests` | 10/10 |
| `BarChip.Flow.Tests` | 13/13 |
| `BarChip.Hardware.Tests` | 12/12 |
| `Instrument.Tests` | 15/15 |
| `BarChip.Data.Tests` | 6 项通过；SQL Server、Oracle 因未配置专用测试库跳过 |
| `BarChip.View.Tests` | 153/159；六项未通过用例见下表 |

使用独立构建目录避免正在调试的应用占用默认输出：

```powershell
dotnet build BarChip.sln --artifacts-path "$env:TEMP/BarReadability20261027/build" -p:GenerateDocumentationFile=true -p:NoWarn=1591 -v:q
dotnet "$env:TEMP/BarReadability20261027/build/bin/BarChip.View.Tests/debug/BarChip.View.Tests.dll"
```

| 未通过用例 | 实际失败位置与现象 |
| --- | --- |
| `TestClassificationInteraction` | 测试从分档 ComboBox 的可视树查找 `ToggleButton`，未找到目标元素 |
| `TestParameterWorkspace` | 期望计量卡片固定为 420 × 320；当前自动高度为 110 或 100 |
| `TestComposition` | “应按类型复用配置”断言失败 |
| `TestInvalidConfiguration` | 期望的 `InvalidDataException` 没有抛出 |
| `TestStationMigration` | “初始化迁移不得自动保存”断言失败 |
| `TestStationDeviceAccess` | 测试尝试更换已有设备型号，被当前硬件服务的型号保护拒绝 |

上述失败涉及的业务实现及运行时 XAML 与本次整理前的工作区快照一致；例如计量卡片原本已经使用 `Height="Auto"`。本次没有通过放宽这些断言或改变业务行为处理失败项。这是源码对照结果，未另行构建完整历史版本运行对照测试。

注释写入前后逐文件比较 C# 语法标记；XAML 比较忽略排版及设计时属性，确认整理不改变运行时元素和属性。工作期间另行更新的校准注册、温控行为、校准页面和光谱接口保留原状。为保持测试与当前光谱接口一致，同步了示例及测试替身的 `CalcOsaData` / `OsaPoint` 签名，并移除了 EA 页面测试对已不存在的 `ScanEnabled` 属性与控件的引用。

以下为历史验证记录，历史通过数不代表本次全量结果。

## 新增工位时底层列表变白（2026-10-23）

通过真实参数页的 `AddStationCommand` 复现：HandyControl Dialog 禁用底层页面后，曲线类型列表及 Series 列表的系统模板将实际背景从透明改为白色。`PlotList` 改用局部无描边模板，保留列表原有选择、滚动与虚拟化能力，禁用时沿用页面背景；未修改全局主题或弹窗遮罩。

回归覆盖深色→浅色→深色、连续打开和取消新增、确定新增、底层禁用与恢复、曲线选择保留及实际背景一致性。工位测试 **10/10**，曲线编辑器实际 WPF 测试 **1/1**，应用编译 **0 错误**。

## 工位真实弹窗文字与滚动修复（2026-10-23）

设备名称、字段标签和下拉候选项显式使用主题文字画刷，修复 Dialog 中深色背景上的黑字。批量列表移除内层 ScrollViewer，由主区域统一滚动；关闭的替换 ComboBox 将滚轮转交主区域，防止误换设备。菜单展开后保留内部滚动，主区域位置变化时关闭浮层。

在真实 HandyControl Dialog 中新增回归：深浅主题文字对比度、批量列表统一滚动、聚焦但关闭的 ComboBox 不误换设备、菜单滚动及底部滚轮不影响外层、Esc 只关菜单、主区域移动关闭浮层。工位回归 **9/9**，`BarChip.App` 与 `BarChip.View.Tests` 正常构建均为 0 错误；检查实际深浅主题截图，未使用实体设备。

## 工位界面底色分层（2026-10-23）

保留现有工位弹窗、摘要及流程属性栏布局。输入框、批量添加展开区、替换下拉框和弹出菜单使用局部无描边样式，以底色显示层次、悬停、选中和键盘焦点；替换框高度适配名称与型号，不覆盖全局控件样式。

最终使用完整工作区正常构建（`-c StationKeysValidation -m:1`）：`BarChip.App`、`BarChip.View.Tests` 均为 0 错误，仍有现存编译与依赖警告。工位回归 8/8，通过批量多选、Key 校验、替换、保存/取消、迁移、跨工位隔离、双表执行与脚本测试。检查深浅主题实际 WPF 截图，包括展开多选列表、替换菜单和输入框焦点反馈；保留原生切换与 Esc 关闭操作。摘要布局验证 1920、1366、1000 宽度。测试使用模拟连接，未联机操作实体设备。

## 简化 Action 设备调用（2026-10-23）

删除设备声明特性及其反射读取；Action 只需在执行代码中按工位 Key 申请、获取设备。编辑器不再推断编译后 Action 的设备清单，实际解析结果由运行日志提供；脚本字面量的自动提示保留。无需重复配置 Key。

移除后 `BarChip.App`、`BarChip.View.Tests`、包含文档示例的 `BarChip.Hardware.Tests` 编译通过。WPF Station 回归 8/8，验证无设备声明的双源表 Action、跨工位隔离、替换、脚本调用和错误提示。

## 工位多设备 Key 接入（2026-10-23）

- `BarChip.Hardware.Tests`：12/12，包含同类多台按 Key 获取、类型检查、物理设备 ID 共享锁、部分申请取消和释放，以及更新后的文档 Action 示例。
- `BarChip.Flow.Tests`：13/13。
- WPF `--filter Station`：8/8，包含旧文件迁移、显式空集合、双源表实例、跨工位 Key 隔离、替换和运行快照、自定义 Key 脚本、编辑/取消/保存、实际控件及只读引用面板。
- WPF `--filter MotionHardware`：2/2，包含运控配置、运行、工位选择、保存恢复和界面。回归发现并局部修正硬件页浅色辅助文字对比度，未改全局主题。
- 流程相关 WPF 回归首次 14/15；唯一失败是 `TestOperationFlowOrder` 等待超时，在独立构建后单独复跑通过。其余流程编辑、试运行、脚本、快照和布局测试通过。
- `BarChip.App` 和 `BarChip.View.Tests` 均构建通过。使用 `-c StationKeysValidation -m:1` 避免共享工作区并发 WPF 编译争用默认 obj 目录；仍有项目现存的目标框架/依赖警告。
- Monaco `node build.mjs` 成功，补全支持单台与双源表按 Key 申请；更新 bundle 后真实 WebView2 / Monaco 编辑、诊断、应用与取消测试 1/1 通过。深浅色 WPF 弹窗已检查，摘要验证 1920、1366、1000 宽度；HTML 原型此前已验证 1920、1366、768、390。

验证使用测试连接、模拟驱动或本机 TCP，不连接实体仪器。设备 Key 对应整台设备；流程节点不新增硬件选择参数。编译后的 Action 和动态脚本 Key 在运行时验证，编辑保护只覆盖脚本文本中可识别的字面量。以下为历史验证记录。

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
