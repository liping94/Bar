# CurvilinearView 原生 WPF 实现评估

结论：可以使用项目现有 WPF、ScottPlot 5.0.55 和 MVVM 体系实现已认可的类型配置 HTML。已核对仓库代码并完成独立的 ScottPlot 能力验证；没有发现阻断实现的库能力限制。本文记录实施前的评估；当前已完成原生实现，最新入口、接入方式和验证见 [实现说明](curvilinear-wpf-implementation.md)。

## 已核对的工程条件

- `BarChip.View.csproj`：`net6.0-windows`、`UseWPF`、Prism.Wpf 8.1.97、ScottPlot.WPF 5.0.55。
- 评估时 `CurvilinearView.xaml` 是空视图，已在 `ConditionNavigationModule` 注册。
- 评估时 `CurvilinearViewModel` 继承 `StationPageViewModel`；基类是 Prism `BindableBase + INavigationAware`，通过工位参数导航。
- 项目已有 CommunityToolkit `[RelayCommand]` / `AsyncRelayCommand`、`ObservableCollection`、`IDataErrorInfo`、HandyControl 对话框和命令事件适配实践。
- `OperationPlot` 是 `ContentControl + WpfPlot` 适配器，ViewModel 不持有图表控件；已具备依赖属性、延迟创建、释放与 Dispatcher 合并刷新机制。
- `ThemeService` 支持深浅色切换；`BarChip.Share/Styles/Setting.xaml` 已定义语义画刷。`LocalStorage` 已有临时文件写入再替换的保存机制。

## ScottPlot 能力验证

使用与主项目相同的 ScottPlot.WPF 5.0.55，在隔离目录编译并运行了小型 WPF 程序。实例化真实 WpfPlot 并通过其 Plot 绘制 PNG，未启动正式应用或连接设备。

已验证：

- 2 根 X 轴、3 根 Y 轴，包括同侧多轴；新增和移除轴。
- 每条 Scatter 分别指定 XAxis 和 YAxis。
- 手动范围、单轴着色、线宽和虚线样式。
- `NumericFixedInterval` 固定主刻度、`LabelFormatter` 数字格式。
- `NumericManual.AddMajor / AddMinor` 主次刻度，以及指定轴对的 `DefaultGrid`。
- 中文轴标题及图例。字体名称直接查找在本机出现缺字；显式注册系统中文字体的常规和粗体字形后已验证显示正常。

自动刻度可使用 `NumericAutomatic + EvenlySpacedMinorTickGenerator`。固定间隔与次刻度组合需要适配生成，限制刻度总量，并在范围变化后重新计算。不能把 HTML 的 SVG 渲染代码直接当作 ScottPlot 的实现。

上述验证证明绘图 API 可满足功能要求，不代表完整编辑页、共享刷新和最终视觉已经验收。

## 实现边界与 MVVM 分工

| 位置 | 职责 |
| --- | --- |
| `Views/CurvilinearView.xaml` | 页面入口；类型列表、轴列表、预览、Series 绑定表、属性页签及弹层 |
| `Views/CurvilinearView.xaml.cs` | 保持初始化职责；不承载增删、保存或配置业务逻辑 |
| `ViewModels/CurvilinearViewModel.cs` 及编辑子 ViewModel | 当前选择、类型草稿、轴和 Series 属性、校验、命令、保存状态 |
| 独立类型配置模型 | ConfigId、Name、Revision、Axes、Series、默认标题与图例；不引用 WPF 控件或 ScottPlot 对象 |
| 类型配置服务 | 共享配置库、持久化、版本检查、保存成功后的变更通知 |
| `Uc/OperationPlot.cs` 与可复用渲染适配器 | 根据参数创建坐标轴、绘制曲线、应用主题和字体、管理生命周期 |

沿用现有 Prism 与 CommunityToolkit 的组合，不引入另一套 MVVM 框架。属性变化使用 `SetProperty`，集合使用 `ObservableCollection`，按钮绑定命令，弹层状态绑定 ViewModel。颜色编辑复用 HandyControl 的 ColorPicker 与项目已有命令事件适配。

ScottPlot 对象的创建、坐标换算、控件 Loaded / Unloaded、颜色转为 ScottPlot.Color 属于视图适配职责，放在封装控件中。ViewModel 只提供数据和配置快照，不能查找命名控件再调用 Plot。

## 配置归属与复用

根据后续确认，入口调整为“测试参数 → 公共参数 → 曲线坐标”，通过 CommonParameterRegion 实现子导航。CurvilinearViewModel 不从 StationCondition 取得或保存类型参数，切换工位不重建、清空或复制类型库。

配置库由独立单例服务按 ConfigId 管理，持久化复用现有 LocalStorage 机制，使用独立配置文件。实际图表只保留自己选择的 ConfigId 和数据映射：

```text
LIV 类型定义 ──→ 图表 A：LIV + A 的 X/Y 数据
            └─→ 图表 B：LIV + B 的 X/Y 数据
EA 类型定义 ───→ 图表 C：EA + C 的 X/Y 数据
```

保存成功后，引用相同 ConfigId 的图表收到新快照并使用各自数据刷新；未保存草稿仅供编辑器预览。实例缩放、平移和自动范围计算不能写回共享类型。缺失数据键时保留轴和配置并显示空状态。

现有 OperationPlot 每次 Draw 清图重建 Scatter，仍使用固定线宽、RightAxis 和全图 AutoScale。需扩展为配置驱动并保留旧绑定的兼容路径。不能只完成编辑页而让实际消费端继续忽略配置；首页接入时使用同一渲染逻辑，并保证新数据不会覆盖手动范围。

当前实现已使用公共参数入口；零工位时也可以管理曲线类型，不需要创建工位。

## 主题与视觉还原

1. 原生 XAML 布局，沿用原型的类型列表、坐标轴管理、中心预览及 Series 表、右侧属性面板。使用自定义样式与模板还原列表选中态、控件间距、圆角、线型按钮和页签。
2. 页面背景、面板、输入框、文字和状态颜色使用现有 `AppBackgroundBrush`、`SurfaceBrush`、`InputBrush`、`TextPrimaryBrush`、`TextMutedBrush`、`AccentSoftBrush` 等 `DynamicResource`。不把 HTML 色值整套写进 XAML，也不覆盖全局主题样式。
3. 轴和 Series 的自定义颜色属于用户配置；控件背景、默认文字、网格和图例遵循主题。深浅色切换只更新视觉资源，不重建 ViewModel 或清空草稿。
4. ScottPlot 不会自动继承全部 WPF 画刷和字体，需通过依赖属性变化同步刷新；中文字体解析集中处理，不依赖某个开发机的固定字体路径。
5. 实际页面外层已有导航栏、工位栏和条件页签，不重复绘制 HTML 顶部的应用壳。以宿主剩余内容尺寸设计 Grid 比例、最小宽度、滚动区域及必要的紧凑布局。
6. 字体抗锯齿、原生下拉框与 Skia 曲线绘制会与浏览器有差异。高还原以真实窗口截图逐项校准布局和视觉层级，不预先给出未经测量的还原度百分比。

## 实施与验收顺序

1. 建立类型模型、编辑 ViewModel、校验和共享配置服务；覆盖草稿隔离、复制、改名、保存失败和重载。
2. 完成配置驱动的 ScottPlot 适配，验证多轴绑定、刻度、手动/自动范围及中文字体。
3. 在 CurvilinearView 完成与 HTML 对应的 XAML 和交互，接入现有导航与主题。
4. 实际图表按 ConfigId 使用相同配置及独立数据，验证一处保存、多处更新和新数据保留样式。
5. 沿用 `BarChip.View.Tests` 的真实 WPF 宿主、绑定错误监听、截图与控制台断言方式，测试 1366×768、1920×1080 窗口，100% / 125% / 150% DPI，深浅色主题和页面切换。

重点验收：类型库不随工位变化；同一类型可被多图引用；各图数据独立；新增 X/Y 轴不受固定左右轴限制；无效输入阻止保存；保存失败不改变生效版本；主题切换保留草稿；释放/重建图表无订阅泄漏；正常操作无 WPF 绑定错误。


