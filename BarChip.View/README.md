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

## 参数迁移

`系统设置 → 参数迁移` 用于把本机 `%LocalAppData%\Pss\Storage` 中的已保存配置迁移到另一台电脑。导出包使用 `.barparams` 扩展名，内部是带 SHA-256 校验的 ZIP 参数包；页面可以单独选择测试计划、硬件、机台设置、显示偏好、数据存储路径和数据库配置。测试计划模块会连同工位条件、流程、曲线、分档、校准以及 CSV 模板一起导出，运行记录、日志、权限库和账号不会导出。

导入会先解析和校验所有文件，再把所选内容暂存到 `ParameterTransfer` 目录；真正覆盖在下次启动、所有配置服务尚未读取之前完成。提交前自动备份目标文件，并通过事务日志在启动中断时恢复原配置。扩展模块时同步修改 `ParameterTransferService.Modules`、`IsAllowed` 和 `ValidateContents`，同时补充中英文资源；涉及设备地址、报表路径、数据库凭据或校准值的模块应保留导入前确认提示。
详细使用、文件清单与备份恢复说明见 [参数迁移说明](参数迁移说明.md)。

## 核心实现入口

全局界面字体在 [Fonts.xaml](../BarChip.Share/Styles/Fonts.xaml) 的 `UiFontFamily` 维护。更换字体时修改这一个资源，重新构建并启动客户端。可直接填写已安装的字体族名。需要随应用打包时，将 TTF 或 OTF 放入 `BarChip.Share/Fonts/字体目录`，并参照默认值填写资源 URI 和字体族名。默认 MiSans 包含 Regular 和 Semibold，WPF 标准字重分别匹配这两个字形。应用窗口通过共有样式继承该字体，图表和参数预览也读取同一配置。脚本代码、CSV 模板和日志的对齐场景使用专用等宽字体。

生产页底部的 [测试记录列设置](测试记录列设置说明.md) 说明公共列、工位单值和测点候选、合格着色、同轮跨工位行对比和新增结果字段的接入方式。

生产页的「今日良率」入口位于 [OperationView.xaml](Views/OperationView.xaml) 的工具栏中。`YieldToggle` 是 `ToggleButton`，`YieldPopup` 紧跟在它下面，两者双向绑定到 `OperationViewModel.IsYieldOpen`。打开时查询当日统计，再点按钮、点击弹层外、按 Esc 或离开生产页会收起弹层。`PopupAnchor.FollowPlacementTarget` 在窗口移动或工具栏重排时保持弹层对齐按钮。

「记录为模拟」绑定 `RecordSimulation`，启动任务时固定记录类别，默认正式。「生产统计」弹层的「模拟数据」绑定 `ShowSimulationStatistics`，切换后按当前时间范围查询该类别。顶部「今日良率」显示当天正式数据的良率。

测试操作页的运行信息栏依次显示 WaferNo、Operator、下料位置、工单号、工号、Recipe 和下料方式，宽度不足时按字段换行。Operator 显示当前登录人员，其他字段绑定 `OperationViewModel.Settings` 下的 `OperationCondition`，运行时锁定。启动任务时冻结输入并写入轮次配置快照，WaferNo 继续随测试结果和 CSV 保存。新增下料方式时，在 `OperationUnloadMethod` 和中英文语言资源中补充选项。下料位置和方式用于记录本次运行信息，物料控制器沿用现有调度配置。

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

流程画布以位置、符号、颜色及线型区分出口：右侧蓝色继续路线、底部红色 ! 点线；条件出口为右上绿色 ✓ 实线、右下橙色 ✕ 虚线。不常驻显示正常／异常文字，悬停查看用途。选中及改接保留出口语义，输入支持多线汇合。开始和结束每根 Bar 各一次，所有中间节点按每颗 Chip 执行，不提供执行阶段选择。信号目标下拉框来自当前型号的等待节点，不另设信号配置页面。`Services/Operation/ProductionRunCoordinator.cs` 持有同一料盒的信号会话并处理组内联动取消，下次正常“开始”自动恢复已停止的失效协作组。试运行会话独立，面板支持手动发送测试信号；“提前结束”独立显示并保留部分记录。配置和维护说明见 [工位协作与分支流程](../BarChip.Flow/工位协作与分支流程.md)。

生产开始或进入流程编辑器时，按需加载 `Profiles/FlowRuntimeModule`。该模块先调用 `FlowServiceRegistration.Register`，注册动作目录、脚本服务及通过容器创建独立 Action 的工厂，再注册 Flow 类库的 `OperationExecutionService`。运行服务要求宿主在构造时提供 Action 工厂；新增动作程序集统一追加到此调用中。首页延迟加载由 `Services/Operation/OperationExecutionFactory` 负责。

`AppContext` 协调型号切换、统一保存及草稿恢复。设备目录变化通过 `SourceRangeSynchronizationService` 同步所有工位的档位引用，即使对应条件页面尚未打开也会同步。

「测试参数」左侧用分割线区分公共参数和工位参数。各入口带有对应图标，当前项用高亮、强调线和加粗文字标识。工位页顶部横向显示工位卡片和搜索框，卡片包含工位名称、前缀与索引。公共参数页的工作区直接显示公共表单。点击任意工位子页，会直接打开上次使用工位的该子页；上次的工位已停用或移除时，使用当前计划中的首个启用工位。点击工位卡片时保留当前子页。LIV 的扫描与时序预览在「LD 加电条件」卡片内展开。

`TestSettingViewModel` 维护菜单、工位、子页和保存状态。`ConditionBaseView` 提供共享工位栏，`ConditionBaseViewModel` 通过 Prism 子区域加载指定视图。公共参数由外层区域直接加载，两类视图共享保存按钮模板。扩展工位子页时在 `ApplicationPermissions` 与条件导航模块中登记，并在 `Resources/Styles/Navigation.xaml` 配置菜单图标。

「公共参数」用于编辑当前计划共用的 Chip 与 Bar 规格、定位与打点、电压判定与 LIV 恒流检查。首颗识别偏移以像素为单位。「保存全部」保存当前计划。NG 打点和 LIV 恒流检查关闭时仍保留各自的数值。

`ProcessCondition.CommonTestSettings` 持有计划级字段。每根 Bar 的 Chip 数沿用当前料盒规格 `ChipsPerBar`，保存后运行页按新颗数刷新料盒布局。复制计划时可单独选「公共参数」，料盒规格随「运行默认值」复制。扩展字段时同步更新 `CommonTestSettings`、公共参数页绑定和中英文资源，字段提示与保存共用模型校验。Action 的读取方式见[运行参数接入说明](../BarChip.Flow/运行参数接入说明.md#读取公共参数)。

「系统配置」的页签栏右侧统一提供「保存更改」，也可按 `Ctrl+S`。两种入口都执行当前页签 ViewModel 的 `SaveCommand`。硬件配置保存当前选中的设备，数据配置保存连接列表，测试设置和数据存储分别保存各自的配置。新增可保存的页签时，在对应 ViewModel 提供 `SaveCommand` 及其可执行条件。

「系统配置 → 测试设置」管理整机的测试结束方式、报警阈值、字符识别、Chip 视觉判定和 NPLC 换算参数。配置由 `MachineTestSettingsStore` 写入 `%LOCALAPPDATA%\Pss\Storage\MachineTestSettings.json`，切换或复制测试计划时继续使用同一份机台配置。选择按 Chip 数量结束时，颗数沿用计划内的 `ChipsPerBar`。

生产、启动预检与编辑器试运行在启动时读取已保存的机台设置，生产记录同时保留本次使用的值。增减设置时同步维护 `MachineTestSettings`、同名视图和 ViewModel、中英文资源及字段校验。Action 接入见[运行参数接入说明](../BarChip.Flow/运行参数接入说明.md#读取机台测试设置)。

「系统配置 → 数据存储」在左侧使用 `ContainerFrame` 卡片配置本机存储路径、可启用的服务器路径和生产数据保留天数，在右侧维护按 `Key` 索引的自定义文件路径列表。列表第一列为后台读取使用的唯一 `Key`，第二列为用途说明，第三列提供「设置」和删除操作，支持新增、删除和行双击打开面包屑路径编辑器弹窗。

`DataStorageSettingsStore` 将设置独立写入 `%LOCALAPPDATA%\Pss\Storage\DataStorageSettings.json`，所有型号共用该设置。每次生产 CSV 导出读取已保存的路径，本机保存成功后才复制到已启用的服务器目录。Action、C# 脚本或后台服务可通过 `context.ResolveFilePath(key)` 或 `IFilePathTemplateService.ResolveAsync(key, ...)` 读取并结合运行时上下文（Bar、时间、工位、Chip、测点索引等）生成目标路径，详见 [自定义文件路径模板](文件路径模板说明.md)。

「发散角测试条件」位于「光谱测试条件」之后，按当前工位编辑扫描角度、峰值功率比例、移动平均点数及远场加电时序。时序复用 `LivTimingMode`。勾选 `Ith+` 后，LD 加电电流按阈值电流加上所填偏移解释。切换时序或暂停使用 EA 电压、SOA 电流时保留已填值。功率检测档位读取与「LD 加电条件 → 功率档位」相同的源表目录，两页各自保存选择。更换该源表后需重新选择档位。

参数保存在 `StationTestSettings.DivergenceCondition`，支持按模块复制计划。扩展字段时同步维护 `DivergenceCondition`、同名 ViewModel 与视图，以及中英文资源。字段提示、保存和运行快照共用模型校验。后续接入发散角采集 Action 时，从 `OperationRunData.Settings.DivergenceCondition` 读取本次工位的条件。

点击 LIV 的 LD 卡片右上角的眼睛图标，在卡片下方展开当前条件的电流扫描与时序波形。预览随参数区一起滚动，展开时把偏置、档位和采样条件下移，再次点击即可收起。`TestConditionViewModel.IsLdPreviewOpen` 管理开关，`LivParameterPreview` 负责绘制波形。

LIV、EA 和 SOA 共用条件页签。标签默认按列表位置显示 `LIV 1`、`EA 1`、`SOA 1` 等编号，右侧提供重命名、新增、复制和删除图标。点击重命名后在工具栏下方编辑名称，确认或按 Enter 保存，按 Esc 取消，清空名称可恢复自动编号。名称保存在对应的 `TestConditionConfiguration.Name`，跟随条件复制、排序和型号保存。共用样式在 `Resources/Templates/TestConditions.xaml` 维护。

选中条件后，在左侧编辑扫描、采集和偏置，在右侧维护该组的计量点或定点。宽窗口由右侧点表填充剩余高度，窄窗口上下排列参数与点表，内容超出时可滚动。视图通过 `ResponsivePairPanel.ViewportHeight` 将滚动区的高度传给表格。

测试条件菜单和条件标签使用主题底色区分默认、悬停和选中状态。LIV 的类别与点数显示在点表上方。选中点位后，右侧属性栏随选中行更新，并与表格横向分配空间。详细操作见 [计量点工作台](计量点工作台说明.md)。

每组 LIV 条件各有一个 EA 和 SOA 偏置。每组 EA 条件包含 SOA 偏置、扫描及实测点。每组 SOA 条件包含 EA 偏置。模式为关闭、电流（mA）或电压（V）。偏置输入框始终可见，关闭时禁用。切换模式后重新输入数值，零为有效值。保存全部及运行快照会检查条件和点位，字段错误显示在对应输入框旁。

同一工位有多组 LIV 条件时，在各 LIV 节点手填「LIV 条件索引」。填 `1` 读取 `LIV 1`，填 `2` 读取 `LIV 2`。增删或调序后，按实际需要调整节点索引。流程连线决定执行顺序。LIV 曲线和 Ith 结果按节点 ID 区分。CSV 模板的条件字段按页签位置取值，Vf 点以 `PointId` 绑定，名称显示所属条件序号。运行侧见 [运行参数接入说明](../BarChip.Flow/运行参数接入说明.md)。

旧测试条件采用新列表重新录入，已有 LIV 节点需补填索引。保存型号后写入新结构，读取型号时清除旧版 CSV 模板。

光谱测试点按索引平铺在同一张表中，显示名称、条件、带单位及 Ith 的取值和补偿参数。操作列提供编辑和删除，单击行只选中。新增按钮和编辑操作使用 `HomePage` 对话框宿主居中显示编辑表单。新增和已有点都使用独立草稿，确认后写入当前工位，取消或按 Esc 时丢弃。新增点初始为指定电流，在编辑表单中可以切换为指定功率。表单复用计量点模板。补偿系数 `k` 与偏移 `b` 保存在各点的 `ConditionBaseItem.Compensation`，默认值为 `1` 和 `0`。

光谱点使用 `SpectralPointCondition`，继承通用单值点。中心波长、Span 范围、EA 电压、分辨率和灵敏度各自记录启用状态，关闭后仍保留输入。分辨率预填 0.1 nm，灵敏度模式预填 NHLD，MS9740 使用的视频带宽预填 1000 Hz。分辨率与灵敏度初始关闭。只有一台已识别的光谱仪绑定到工位时，编辑器按型号显示灵敏度模式或视频带宽。设备未确定时可分别预设两种值。切换指定电流和指定功率时保留点的这些设置、点 ID 和补偿。通用字段复用 `Resources/Templates/Metering.xaml`，分辨率和灵敏度由 `SpectralPointEditorDialogViewModel` 提供给光谱点编辑弹窗。接入实际采集时由光谱 Action 读取当前点配置。

光谱使用可留空号的固定索引。输入索引后按 Enter 或离开字段生效，目标索引已占用时，原占用点从配置集合移除，正在编辑的点保留 `PointId`、名称和补偿并占用该索引。添加通常取当前最大索引加一。默认名称为 `Osa0`、`Osa1` 等，由通用计量编辑器选择未占用的名称，和索引分别维护。切换指定电流或指定功率沿用计量点的类型转换，新条件保留同一个点的公共属性。

添加和编辑都在 `MeteringPointEditorFields` 中修改独立草稿，点击「确定」后才写入当前工位的测试点集合，并处理重复索引。取消或按 Esc 会丢弃草稿。已有点确认编辑时保留原 `PointId`，改索引后由新点替换目标索引上的旧点。对话框固定居中，内容超出可用高度时在表单内滚动。

光谱页面按光谱仪工作参数、OSA 加电时序条件、测试点条件排列。工作参数可设置测试开关、DFB 或 FP 分析模式、中心波长，以及分别启用 Span、谱宽衰减和 MASK。分辨率与灵敏度在测试点的新增或编辑弹窗配置。加电时序支持连续和脉冲模式，时间以微秒保存。关闭可选项或切换时序模式时，输入值仍随配置保存，重新启用即可继续使用。

`StationCondition.SpectralCondition` 统一保存工作参数、加电时序和测试点。`SpectralConditionViewModel.Parameters` 提供当前编辑条件，`SpectralMetering` 通过共享 `MeteringGroupViewModel` 编辑测点。Action 从本次工位快照的 `data.Settings.SpectralCondition` 读取；扩展时更新配置模型、`Parameters` 绑定和中英文资源。结果包含中心波长、峰值功率和边模抑制比。

新工位的 SOA 定点、光谱测试点和波长差规则从空列表开始。第一个 SOA 定点由「添加定点」创建，输出编号为 `Po1 / Vf1 / Im1`。SOA 和 IRVR 定点、光谱测试点和波长差规则的表格高度均为 230 DIP，超出后在表内滚动。已有工位按保存的配置加载。空表格复用共享空态插图。

「波长差规则」随当前工位的光谱条件保存，可添加多条。被减点和减数点的选项来自当前工位的 `SpectralMetering.Points`，界面显示测试点名称，配置保存 `PointId`。测试点改名或更改索引后，规则仍引用原点位。点击删除按钮移除被引用的点前会确认。引用的点被移除后，启用规则需要补选点位才能保存或运行。规则名称须在工位内唯一，比较时忽略大小写和首尾空格。

运行时由「波长差计算」填充 `ResultItem.WavelengthDifferences`。已启用的规则可用于合格判定、分档、记录列和 CSV，结果会随工位记录保存。Action 可调用 `GetWavelengthDifference` 读取，或直接按规则 `PointId` 查找。维护规则字段时检查 `WavelengthDifferenceRule`、`WavelengthDifferenceRuleViewModel` 和中英文资源。取值示例见[流程说明](../BarChip.Flow/README.md#波长差计算)。

分档页的通知分为测量点来源和档位配置：`PointSourceObserver` 监听配置点集合及其属性；`ClassificationViewModel.OnConfigurationChanged` 监听档位名称、颜色，通过 `Edited()` 重新校验并发布工位配置变更。重构测量点监听时应保留档位订阅，切换工位时成对解绑，避免校验提示不更新或旧工位触发刷新。

设计时数据上下文使用实际 ViewModel 类型及 `IsDesignTimeCreatable=False`。这提供绑定类型提示，不自动建立硬件连接或读取正式配置。XAML 元素、属性分行，业务资源组织见 [资源说明](Resources/README.md)。

## 对象复制与映射

界面层的同类型全量复制统一通过构造函数注入的 `IMapper` 完成，映射集中在 `Profiles/MappingProfile.cs`。光谱点编辑、工位草稿、账号改密副本和运行图表按约定复制属性；新增同名字段无需再添加逐属性赋值。启动注册时执行 `AssertConfigurationIsValid()`，新增映射后应验证配置。

工位映射创建独立的设备绑定和通道分配列表，并在回写现有对象时通过属性 setter 发出通知，保留原对象上的绑定和事件订阅。列表中的不可变记录可以共享。图表复制共享采集曲线和配置服务，独立复制曲线配置快照，视口使用新实例。新增可变引用字段时，要明确是否需要独立映射，不能仅凭同名字段默认判断为深复制。

底层配置沿用 `DataSnapshot.Copy`：流程节点、连线和参数字典递归复制，EA 点复制后只覆盖指定的 `PointId`；CSV 字段编译复制完整绑定后只调整格式。只更新部分业务字段、类型切换和不同模型之间的投影继续明确表达更新范围。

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
- [计量点工作台](计量点工作台说明.md)说明类别列表、点位编辑浮层和执行顺序维护。
- [测试参数布局原型](Prototype/TestParameters/README.md)可离线查看公共参数和 10 个工位子页，演练表单、点位、规则及曲线预览。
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
- [自定义文件路径模板](文件路径模板说明.md)介绍「系统配置 → 数据存储」的路径列表维护、面包屑与文本模式编辑、占位符扩展格式及后台按 Key 解析接口。

从根目录执行 `dotnet build BarChip.View/BarChip.View.csproj`；界面修改后在开发环境中人工检查绑定、交互、主题和语言。脚本网页改动才需要进入 `FlowEditorWeb` 执行 `npm ci`、`npm run build`。

图表叠层的显示状态通过 ChartOverlayVisibilityConverter 读取标题、绘图错误和采集错误，避免在样式触发器中跨命名范围引用模板元素。HandyControl 取色器的 SelectedBrush 只接受 SolidColorBrush，直接绑定的颜色草稿属性应保持该类型。

### 登录密码输入与规则

登录页复用 AccountPasswordBox，保留锁图标，右侧眼睛按钮切换明文与掩码，通过双向绑定同步密码。修改密码只要求至少一个非空白字符，不限制长度或组合，允许与原密码相同；仍需验证原密码及两次新密码一致。用户管理创建凭据也使用非空白校验。维护时同步调整 AccountDialogViewModel、界面提示和 PasswordCredential。

### 统一提示与确认

所有 Growl 通知和确认固定使用 `HomePage` Token。主窗口的统一宿主位于 `DialogContainer` 外层，确保用户与角色等弹窗打开时仍可点击提示；页面不再注册独立宿主。登录阶段由登录窗口承载同一 Token，`BarChip.Share.Uc.GrowlHost` 在 Loaded / Unloaded 时交接注册，主窗口隐藏时不抢占登录提示。

数据库重新读取、导入覆盖草稿、删除连接和撤销修改统一调用 `PermissionConfirmation.ConfirmAsync`。等待期间禁止编辑，取消时保留输入；离页或账号变化时取消待确认操作并关闭添加对话框。确认帮助类仅移除当前提示，不能用 `Growl.Clear("HomePage")` 清空其它通知或确认。原生文件选择器继续用于选择 JSON 文件。

## EA 测点条件

EA 条件页按工位和条件组管理扫描、共用采集条件、SOA 偏置和测点。左栏编辑参数，测点的类型筛选和「添加」位于表格顶部。选中行时，点位编辑与表格并排显示在右侧，点击关闭或按 Esc 会恢复表格宽度。详情修改立即写入当前条件草稿，字段有误时保存会拦截。索引从 0 开始，表示组内测点顺序。

`EaCondition.Points` 保存有序的 `EaPointCondition`。定点只配置电压，反查允许选择扫描首个、末个或唯一交点，新增反查点默认要求唯一。消光比、扣除杂光和相对衰减通过稳定的 `PointId` 引用前光功率点。改名和排序保留身份，被引用的功率点须先解除引用才可删除或更换类型。分类筛选无结果时显示共享空态插图。引用字段无候选项时提示在实测定点中添加前光功率点。

点位类型和编辑字段在 `ViewModels/EaPointEditor.cs`，列表命令在 `ViewModels/EaPointListViewModel.cs`，编辑字段模板在 `Resources/Templates/EaPoints.xaml`。表格、筛选标签和右侧属性栏复用 `Resources/Styles/Metering.xaml`。EaRs、EaDex 可保存电压并显示「待接入」，配置模型始终将两类点保存为停用。接入实测时先确认公式、采样条件和结果单位，再登记测量结果及分档来源。当前 `builtin.ea` 仍是待实现的采集入口。

光谱点 EA 偏置由 `SpectralEaBiasMode` 选择关闭、电压或电流，模式互斥。编辑弹窗参照 SOA 联动偏置，标签、模式、数值和单位在同一行显示；数值框常驻，关闭时禁用。`SpectralPointEditorDialogViewModel` 按模式读写独立的电压、电流字段，切换模式保留原值。测试点行双击和编辑按钮均调用 `EditPointCommand`，使用同一个独立草稿弹窗；单击仍只选择，双击表头、空白区或行内按钮不会额外打开编辑。行双击通过 `Uc/DataGridRowDoubleClick.cs` 附加行为转发，不在视图后台写业务逻辑。光谱 Action 从当前运行点读取完整的 `SpectralPointCondition`，接入实测加电时应按 `EaBiasMode` 选择对应设定值。
