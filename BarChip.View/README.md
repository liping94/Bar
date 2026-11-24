# BarChip.View

WPF 界面与业务编排层。页面采用 Prism 区域导航，命令和属性通知使用 Prism 与 CommunityToolkit.Mvvm，常用控件来自 HandyControl。

## 目录职责

| 目录 | 主要内容 |
| --- | --- |
| `Views` / `ViewModels` | 页面、交互及编辑状态；子 ViewModel 按功能分组 |
| `Conditions` | 型号、工位及各类测试条件 |
| `Models` | 曲线类型、CSV 模板、硬件数据、只读选项和预览记录 |
| `Enums` | 页面状态、显示范围及交互模式枚举 |
| `Validation` | 数据注解的通用字段校验和本地化提示入口 |
| `Utils` | 集合通知等界面工具 |
| `Services` | 按 Flow、Csv、Devices、Evaluation、Operation、Plots、Stations、Appearance、Navigation、Diagnostics 归组的界面服务 |
| `Store` | `AppContext`、测试计划及草稿协调 |
| `Profiles` / `Settings` | 模块导航注册与菜单定义 |
| `Uc` | ScottPlot 渲染、矩阵、计量卡片和交互行为 |
| `Resources` | 业务样式、模板与作用域资源 |
| `FlowEditorWeb` | 仅供 C# 脚本窗口使用的 Monaco 资源 |

页面 ViewModel 保留在 `ViewModels` 根目录，编辑器、节点和行级 ViewModel 放在 `Calibration`、`Csv`、`Database`、`Evaluation`、`Flow`、`Operation`、`Plots`、`TestModels` 子目录。类型与文件统一使用 `ViewModel` 后缀，命名空间对应目录；页面的 partial 文件只拆分该页面自身职责。完整分类依据和维护入口见 [ViewModel 目录整理](ViewModel目录整理说明.md)。

## 核心实现入口

曲线由 `PlotTypeConfiguration` 描述，`StationPlotConfigurationStore` 按工位持久化，`OperationChartInstances` 结合流程来源创建实例，`OperationPlot` 与 `ConfiguredPlotRenderer` 渲染。Action 来源键、运行图表键、Series 数据键分别承担不同的匹配职责。

生产页采用“工位 → 流程节点图表组 → 扫描 / 测量点”：所有工位按宽度排列，每组独立跟随、原位查看和放大。进入光谱后仍保留 LIV 等已完成节点。多工位使用独立滚动的网格卡片，运行按钮直接显示；图表自身的问题只在图内提示，采样刷新保留绘图表面。料盒规格各自保存每根 Bar 的 Chip 数，切换后同步重建当前 Bar / Chip。实现与维护见 [多工位图表监控](多工位图表监控说明.md)。

流程画布使用 Nodify。`FlowConfigurationViewModel` 编辑配置，Flow 类库的 `Runtime/FlowRuntimeServices` 连接动作目录、脚本和工位构建器，`Operation/OperationExecutionService` 负责生产执行。View 只在 `Services/Flow/FlowActionIcon` 中解析 WPF 图标，并在 `Profiles/FlowServiceRegistration` 中组合 Prism 依赖。CSV 模板页面使用原生 WPF，`CsvTemplateDefinition.Compile` 将分组规则展开为通用文件模板。文件放置及完整依赖边界见 [目录职责与依赖约定](../FILE_LAYOUT.md)。

Action 库按 `FlowActionAttribute.Name` 显示名称；CSV 动作显示为“CSV 数据导出”。搜索同时匹配名称、用法、Action Id、C# 类名及当前语言的文案，输入 `CSV`、`builtin.csv-export` 或 `CsvExportAction` 均可定位此动作。修改动作目录后需重新构建并启动应用，目录在流程模块加载时创建。

生产自动 CSV 通过实际路线经过的“CSV 数据导出”节点启用。启动时捕获公共参数，Bar 完整成功后读取已保存模板、组装已有 Chip 记录并导出一次；提前结束、停止、失败以及未选分支不导出。独立任务只使用自己的工位结果。输出使用“文档\PSS BAR\Reports”。字段来源见 [模板字段与数据填充](模板字段与数据填充说明.md)。

流程画布以位置、符号、颜色及线型区分出口：右侧蓝色继续路线、底部红色 ! 点线；条件出口为右上绿色 ✓ 实线、右下橙色 ✕ 虚线。不常驻显示正常／异常文字，悬停查看用途。选中及改接保留出口语义，输入支持多线汇合。开始和结束每根 Bar 各一次，所有中间节点按每颗 Chip 执行，不提供执行阶段选择。信号目标下拉框来自当前型号的等待节点，不另设信号配置页面。`OperationViewModel.Coordination.cs` 持有同一料盒的信号会话并处理组内联动取消，下次正常“开始”自动恢复已停止的失效协作组。试运行会话独立，面板支持手动发送测试信号；“提前结束”独立显示并保留部分记录。配置和维护说明见 [工位协作与分支流程](../BarChip.Flow/工位协作与分支流程.md)。

生产开始或进入流程编辑器时，按需加载 `Profiles/FlowRuntimeModule`。该模块先调用 `FlowServiceRegistration.Register`，注册动作目录、脚本服务及通过容器创建独立 Action 的工厂，再注册 Flow 类库的 `OperationExecutionService`。运行服务要求宿主在构造时提供 Action 工厂；新增动作程序集统一追加到此调用中。首页延迟加载由 `Services/Operation/OperationExecutionFactory` 负责。

`AppContext` 协调型号切换、统一保存及草稿恢复。设备目录变化通过 `SourceRangeSynchronizationService` 同步所有工位的档位引用，即使对应条件页面尚未打开也会同步。

光谱点位的默认名称为 `Osa0`、`Osa1` 等，由通用计量编辑器根据条件类型和序号生成。`SpectralMeteringViewModel` 初始化时固定使用 `DataType.Osa`，避免旧配置中保存的枚举数字因枚举顺序变化被读成 `Vf`。已有点位名称和 `PointId` 保持原样，名称仍可在页面中编辑；维护时不要通过调整枚举顺序修正单个页面的名称。

分档页的通知分为测量点来源和档位配置：`PointSourceObserver` 监听配置点集合及其属性；`ClassificationViewModel.OnConfigurationChanged` 监听档位名称、颜色，通过 `Edited()` 重新校验并发布工位配置变更。重构测量点监听时应保留档位订阅，切换工位时成对解绑，避免校验提示不更新或旧工位触发刷新。

设计时数据上下文使用实际 ViewModel 类型及 `IsDesignTimeCreatable=False`。这提供绑定类型提示，不自动建立硬件连接或读取正式配置。XAML 元素、属性分行，业务资源组织见 [资源说明](Resources/README.md)。

## 国际化与长文本

首页、测试参数、工位、硬件、流程、图表、CSV、账号和权限界面统一沿用 `BarChip.Language` 的中英文资源。静态文案使用 `DynamicResource`，绑定格式使用 `loc:Format`，固定选项使用 `loc:Display` 或共享选项模板。详细维护规则见 [Language 说明](../BarChip.Language/README.md)。

切换语言时，标注的计算属性、图形说明和固定选项立即刷新。菜单、筛选、图表模式和权限判断仍使用稳定键或原始值。CSV 编辑器只刷新显示集合，不走模板修改命令；保留自定义表头、用户名称、选中项和撤销记录。预览中的导出内容仍体现实际模板，不作为普通界面文案翻译。

脚本编辑器从宿主接收同一套 Language 资源中的提示和补全说明，不维护第二份翻译表。语言消息不会重置脚本、光标和撤销栈；修改 `FlowEditorWeb` 源码后要重新构建并同步 `dist`。

文本复用 `TextLayout` 的省略号与全文悬浮提示。按钮、页签和水平排列的标签限制最大宽度；固定标签列与输入区域保留各自空间，不随着英文长度横向撑开。多行说明仅在确有必要的区域显式换行。

回归验证使用仓库外的临时 WPF 程序：检查资源键与占位符配对、语言往返切换、页面加载及有限宽度布局、主题切换、固定选项和编辑状态不变。验证结束删除临时目录，不在仓库新增测试项目；实机设备运行另行验证。

## 专题文档与验证

- [计量点工作台](计量点工作台说明.md)：分类、无分页表格与详情编辑，行内增删改名、零起始索引和顺序维护。
- [ViewModel 目录整理](ViewModel目录整理说明.md)：职责判断、类型去向、命名及 XAML 引用维护。
- [测试计划配置](测试型号配置说明.md)：单文件计划存储、文件名列表、按需读取、复制依赖及切换成功提示；[HTML 原型](Prototype/TestModels/README.md) 保留为设计参考。
- [综合技术说明](../PROJECT_GUIDE.md)：曲线、流程、模板、档位、快照和稳定标识。
- [新增图表类型](新增图表类型接入说明.md)、[硬件配置](硬件配置说明.md)、[系统校准](系统校准页面说明.md)。
- [数据库配置](数据库配置说明.md)：连接列表与四库添加、必填星号和数据注解 ErrorTemplate、JSON 导入、原子保存备份及权限规则。
- [合格与分档接入](合格条件与分档Action接入说明.md)、[指标来源扩展](分档扩展与集合来源接入说明.md)。
- [测量集合声明式接入方案](测量集合声明式接入方案.md)：已实现的来源发现、通用写入、判断、CSV 和固定载荷存储机制。
- [CSV 文件模板](../FileOperation/Csv/DOCUMENT_TEMPLATE.md)。
- [模板字段与数据填充](模板字段与数据填充说明.md)：原生 WPF 双页签工作区、同行操作、行/列及工位整组拖拽、统一指标与格式、字段声明和赋值、工位/测量点匹配及版本 5 模板维护；交互与已确认的 [HTML 原型](Prototype/CsvTemplate/README.md) 对应。

从根目录执行 `dotnet build BarChip.View/BarChip.View.csproj`；界面修改后在开发环境中人工检查绑定、交互、主题和语言。脚本网页改动才需要进入 `FlowEditorWeb` 执行 `npm ci`、`npm run build`。

### 登录密码输入与规则

登录页复用 AccountPasswordBox，保留锁图标，右侧眼睛按钮切换明文与掩码，通过双向绑定同步密码。修改密码只要求至少一个非空白字符，不限制长度或组合，允许与原密码相同；仍需验证原密码及两次新密码一致。用户管理创建凭据也使用非空白校验。维护时同步调整 AccountDialogViewModel、界面提示和 PasswordCredential。

### 统一提示与确认

所有 Growl 通知和确认固定使用 `HomePage` Token。主窗口的统一宿主位于 `DialogContainer` 外层，确保用户与角色等弹窗打开时仍可点击提示；页面不再注册独立宿主。登录阶段由登录窗口承载同一 Token，`BarChip.Share.Uc.GrowlHost` 在 Loaded / Unloaded 时交接注册，主窗口隐藏时不抢占登录提示。

数据库重新读取、导入覆盖草稿、删除连接和撤销修改统一调用 `PermissionConfirmation.ConfirmAsync`。等待期间禁止编辑，取消时保留输入；离页或账号变化时取消待确认操作并关闭添加对话框。确认帮助类仅移除当前提示，不能用 `Growl.Clear("HomePage")` 清空其它通知或确认。原生文件选择器继续用于选择 JSON 文件。
