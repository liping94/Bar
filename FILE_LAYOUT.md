# 目录职责与依赖约定

文件先按依赖和职责选择项目，再在项目中按功能归组。动作执行和图标元数据属于 Flow，WPF 图标转换属于 View，Prism 注册属于宿主组合。

## 项目边界

| 项目 | 放置内容 | 依赖约束 |
| --- | --- | --- |
| `BarChip.App` | 启动、应用资源、全局容器与生命周期 | 组合界面和各业务实现 |
| `BarChip.View` | WPF 页面、ViewModel、编辑模型、配置存储、界面适配与导航注册 | 可以调用业务类库；页面类型不能成为类库的依赖 |
| `BarChip.Flow` | 动作目录、流程配置、脚本、生产执行、测量组合和报告导出编排 | 不引用 View、WPF、Prism 或语言资源程序集 |
| `FlowEngine` | 通用顺序执行、上下文、暂停、取消和日志 | 不认识 Bar、Chip、测试条件或 WPF |
| `BarChip.Common` | 共用业务配置、跨模块结果模型、指标元数据、判定规则、配置复制工具 | 不引用 Flow、View 或 WPF |
| `BarChip.Hardware.Abstractions` | 工位绑定、设备请求、租约及驱动契约 | 不依赖界面配置模型 |
| `BarChip.Hardware` | 设备连接、型号发现、驱动注册、占用与租约实现 | 不读取页面状态 |
| `BarChip.Hardware.Core` | 共享型号特性、TCP 和 COM 通信、驱动基类 | 供源表和开关驱动复用 |
| `BarChip.Switches` | 光开关和电开关接口、型号驱动 | 按型号实现通信协议 |
| `Instrument` / `Spectrometer` / `TcpCommunication` | 源表协议、通道能力、光谱数据及运动控制通讯 | 测试流程组合留给 Flow |
| `FileOperation` | JSON、INI 和通用 CSV 模板解析及写入 | 不认识工位、Chip 或页面 |
| `BarChip.Data.Abstractions` / `BarChip.Data` | 数据访问契约及数据库实现 | UI 通过契约取得服务 |
| `BarChip.PermissionControl` | 账号、角色、权限、存储及权限专用界面 | 不引用业务 View 项目 |
| `BarChip.Share` / `BarChip.Language` | 共享 WPF 控件、主题与语言资源 | 不存放生产执行逻辑 |
| `WinApi` | Windows API 生成配置 | 保留独立平台入口 |

其余小型项目已有清晰边界，保持现有布局。不要为了目录对称增加空文件夹或新类库；新增文件沿用所属模块的组织方式。

## Flow 内部目录

| 目录与命名空间 | 内容 |
| --- | --- |
| `Actions` | 可注册业务动作，包括 CSV 和原始数据导出动作 |
| `Configuration` | `FlowConfiguration`、节点、连线和 `FlowValidator` |
| `Metadata` | `ActionCatalog`、动作与参数描述、`FlowActionIcon` 图标来源和内置路径 |
| `Runtime` | `FlowRuntimeServices`、`FlowDefinitionBuilder`、运行进度和试运行数据契约 |
| `Scripting` | Roslyn 编译执行与脚本设备引用分析 |
| `Operation` | `OperationExecutionService`、轮次计划、`ProductionResultStore`、实时计算的良率与运行图表身份 |
| `Measurements` | 通道配置、启动、读取和停止的业务组合 |
| `Export` | 报告输入、模板提供契约及报告导出服务 |
| `Examples` | 不参与项目编译的独立示例 |

目录与命名空间对应，例如 `BarChip.Flow.Operation.OperationExecutionService`。动作 Id、节点 Id 和曲线数据键不随文件移动改变。

`IOperationStationSettings` 只要求流程图、工位名称和判定计划。View 的 `StationCondition` 继承 Common 的 `StationTestSettings` 并实现此接口。界面与 Action 使用同一套业务配置类型；`OperationRunData` 在构造时自动捕获独立的共用配置，Action 和脚本通过 `Context.GetData<OperationRunData>().Settings` 读取完整测试参数。普通字段只在 `Models/Conditions` 声明一次，无需 DTO 映射。上下文仍保留工位及公共配置快照，供宿主扩展使用。测量点配置遵循 Common 的 `PointSource` 来源及集合通知契约。参数字段、运行生命周期和扩展步骤见 [运行参数接入说明](BarChip.Flow/运行参数接入说明.md)。

`ConfigurationSnapshot.Capture` 位于 `BarChip.Common/Serialization`，沿用配置的 JSON 契约和派生类型信息；型号复制和运行准备共用它。结果数据的反射复制仍由 `DataSnapshot` 负责，两者服务于不同的序列化契约。

## View 服务与流程编辑器目录

| 目录与命名空间 | 内容 |
| --- | --- |
| `ViewModels/Flow` | 流程编辑器的 ViewModel，含 WPF 图标适配 `FlowActionIconSource` |
| `Services/Csv` | 模板字段展示、工位目录与当前型号模板存储 |
| `Services/Devices` | 设备目录、工位设备适配、源表档位同步与温控适配 |
| `Services/Evaluation` | 工位指标目录、分档和合格配置转换、测量点通知订阅 |
| `Services/Operation` | 延迟创建执行服务、生产图表实例、统计展示模型与文件选择器导出 |
| `Services/Plots` | 曲线配置服务、工位曲线存储及导入导出对话框 |
| `Services/Stations` | 跨页面工位选择状态 |
| `Services/Appearance` | 主题与主题偏好 |
| `Services/Navigation` | 权限导航适配 |
| `Services/Diagnostics` | 首屏加载诊断 |
| `Profiles` | 导航模块、`FlowRuntimeModule`、`FlowServiceRegistration` 与映射注册 |

`FlowServiceRegistration` 只组合 Prism、设备服务、动作工厂及试运行数据工厂。生产和试运行统一通过 `FlowRuntimeModule` 按需注册；Action 保持瞬态，每个节点独立创建。新增动作程序集追加到该模块唯一的注册调用中。

`StationHardwareService` 要调度 UI 线程、读取当前设备目录并校验页面配置，因此保留在 View 的设备适配目录；底层连接与租约仍由 Hardware 实现。指标选项包含本地化展示和可观察编辑配置，因此其服务也保留在 View；执行时只把冻结的判定计划交给 Flow。

## 后续维护

1. 新功能先判断是否操作 WPF、Prism、文件选择器或页面可观察集合；有这些依赖的部分放在 View 对应功能目录。
2. 可独立执行的流程和测量规则放在 Flow；跨模块纯数据或规则放在 Common；通用引擎和文件写入器保持业务无关。
3. 跨层传递契约或运行快照。不要通过给 Flow 添加 View 引用来复用一个页面模型，也不要在业务库解析 WPF 图标。
4. 移动文件时一起修改命名空间、容器注册、XAML 命名空间、代码示例和文档链接，不保留旧位置的转发类。
5. 构建整个解决方案。涉及执行边界时，使用仓库外的临时程序检查注册、快照、节点顺序、取消及 CSV 收尾；完成后删除临时程序，不在解决方案添加测试工程。

正在运行的程序可能锁定输出文件，此时可以使用 `dotnet build BarChip.sln --artifacts-path <临时目录>` 独立验证，无需关闭用户的程序。
