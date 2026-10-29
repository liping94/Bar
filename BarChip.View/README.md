# BarChip.View

WPF 界面与业务编排层。页面采用 Prism 区域导航，命令和属性通知使用 Prism 与 CommunityToolkit.Mvvm，常用控件来自 HandyControl。

## 目录职责

| 目录 | 主要内容 |
| --- | --- |
| `Views` / `ViewModels` | 页面、交互及编辑状态 |
| `Conditions` | 型号、工位及各类测试条件 |
| `Models` | 曲线类型、CSV 模板、硬件数据及通用宿主设计器模型 |
| `Services` | 执行编排、设备目录、导出、配置存储和同步 |
| `Store` | `AppContext`、测试型号及草稿协调 |
| `Profiles` / `Settings` | 模块导航注册与菜单定义 |
| `Uc` | ScottPlot 渲染、矩阵、计量卡片和交互行为 |
| `Resources` | 业务样式、模板与作用域资源 |
| `FlowEditorWeb` | 仅供 C# 脚本窗口使用的 Monaco 资源 |

## 核心实现入口

曲线由 `PlotTypeConfiguration` 描述，`StationPlotConfigurationStore` 按工位持久化，`OperationChartInstances` 结合流程来源创建实例，`OperationPlot` 与 `ConfiguredPlotRenderer` 渲染。Action 来源键、运行图表键、Series 数据键分别承担不同的匹配职责。

流程画布使用 Nodify。`FlowConfigurationViewModel` 编辑配置，`FlowEditorServices` 连接动作目录、脚本和工位构建器，执行由 `BarChip.Flow` / `FlowEngine` 完成。CSV 模板页面使用原生 WPF，`CsvTemplateDefinition.Compile` 将分组规则展开为通用文件模板。

生产开始或进入流程编辑器时，按需加载 `FlowRuntimeModule`。该模块必须先调用 `FlowEditorServices.Register`，注册动作目录、脚本服务及通过容器创建独立 Action 的工厂，再注册 `OperationExecutionService`。遗漏该调用会导致单工位、单颗 Chip 也在“开始”节点报“未配置 Action 工厂”。新增动作程序集统一追加到此调用中，不能通过注释注册来优化首页启动；首页延迟加载由 `OperationExecutionFactory` 负责。

`AppContext` 协调型号切换、统一保存及草稿恢复。设备目录变化通过 `SourceRangeSynchronizationService` 同步所有工位的档位引用，即使对应条件页面尚未打开也会同步。

光谱点位的默认名称为 `Osa0`、`Osa1` 等，由通用计量编辑器根据条件类型和序号生成。`SpectralMeteringViewModel` 初始化时固定使用 `DataType.Osa`，避免旧配置中保存的枚举数字因枚举顺序变化被读成 `Vf`。已有点位名称和 `PointId` 保持原样，名称仍可在页面中编辑；维护时不要通过调整枚举顺序修正单个页面的名称。

分档页的通知分为测量点来源和档位配置：`PointSourceObserver` 监听配置点集合及其属性；`ClassificationViewModel.OnConfigurationChanged` 监听档位名称、颜色，通过 `Edited()` 重新校验并发布工位配置变更。重构测量点监听时应保留档位订阅，切换工位时成对解绑，避免校验提示不更新或旧工位触发刷新。

设计时数据上下文使用实际 ViewModel 类型及 `IsDesignTimeCreatable=False`。这提供绑定类型提示，不自动建立硬件连接或读取正式配置。XAML 元素、属性分行，业务资源组织见 [资源说明](Resources/README.md)。

## 专题文档与验证

- [测试型号配置](测试型号配置说明.md)：原生 WPF 型号管理、复制依赖、字段校验、简化布局与切换成功后的 3 秒提示；[HTML 原型](Prototype/TestModels/README.md) 保留为设计参考。
- [综合技术说明](../PROJECT_GUIDE.md)：曲线、流程、模板、档位、快照和稳定标识。
- [新增图表类型](新增图表类型接入说明.md)、[硬件配置](硬件配置说明.md)、[系统校准](系统校准页面说明.md)。
- [数据库配置](数据库配置说明.md)：连接列表与四库添加、必填星号和数据注解 ErrorTemplate、JSON 导入、原子保存备份及权限规则。
- [合格与分档接入](合格条件与分档Action接入说明.md)、[指标来源扩展](分档扩展与集合来源接入说明.md)。
- [测量集合声明式接入方案](测量集合声明式接入方案.md)：已实现的来源发现、通用写入、判断、CSV 和固定载荷存储机制。
- [CSV 文件模板](../FileOperation/Csv/DOCUMENT_TEMPLATE.md)。

从根目录执行 `dotnet build BarChip.View/BarChip.View.csproj`；界面修改后在开发环境中人工检查绑定、交互、主题和语言。脚本网页改动才需要进入 `FlowEditorWeb` 执行 `npm ci`、`npm run build`。

### 登录密码输入与规则

登录页复用 AccountPasswordBox，保留锁图标，右侧眼睛按钮切换明文与掩码，通过双向绑定同步密码。修改密码只要求至少一个非空白字符，不限制长度或组合，允许与原密码相同；仍需验证原密码及两次新密码一致。用户管理创建凭据也使用非空白校验。维护时同步调整 AccountDialogViewModel、界面提示和 PasswordCredential。

### 数据库配置确认提示

重新读取、导入覆盖未保存草稿、删除连接和撤销修改时使用 HandyControl Growl.Ask，由 `DatabaseConfirmation` 页面宿主显示。等待确认时禁止编辑，取消时保留输入；离页或账号变化时取消待确认操作并关闭添加对话框。原生文件选择器继续用于选择 JSON 文件。
