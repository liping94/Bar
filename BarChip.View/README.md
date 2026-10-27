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

`AppContext` 协调型号切换、统一保存及草稿恢复。设备目录变化通过 `SourceRangeSynchronizationService` 同步所有工位的档位引用，即使对应条件页面尚未打开也会同步。

设计时数据上下文使用实际 ViewModel 类型及 `IsDesignTimeCreatable=False`。这提供绑定类型提示，不自动建立硬件连接或读取正式配置。XAML 元素、属性分行，业务资源组织见 [资源说明](Resources/README.md)。

## 专题文档与验证

- [综合技术说明](../PROJECT_GUIDE.md)：曲线、流程、模板、档位、快照和稳定标识。
- [新增图表类型](新增图表类型接入说明.md)、[硬件配置](硬件配置说明.md)、[系统校准](系统校准页面说明.md)。
- [合格与分档接入](合格条件与分档Action接入说明.md)、[指标来源扩展](分档扩展与集合来源接入说明.md)。
- [CSV 文件模板](../FileOperation/Csv/DOCUMENT_TEMPLATE.md)、[界面回归](../BarChip.View.Tests/README.md)。

从根目录执行 `dotnet build BarChip.View/BarChip.View.csproj`；界面回归用 `dotnet run --project BarChip.View.Tests`。脚本网页改动才需要进入 `FlowEditorWeb` 执行 `npm ci`、`npm run build`。
