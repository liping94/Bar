# 公共曲线类型配置 · WPF 实现

> 本文保留旧实现记录。Version 3 的空白创建、自动内部 ID、一次性重置和 Y 轴标题布局，见[新版曲线配置说明](../../BarChip.View/新增图表类型接入说明.md)。下文的模板及固定场景映射已移除。

从测试流程到首页图表的完整开发接入、LIV 的现有数据链路，以及新增 IRVR 的逐文件代码和配置步骤，见 [曲线图表接入与数据流开发指南](../曲线图表接入与数据流开发指南.md)。其中明确区分当前能力与待接入示例，并说明新增业务类型需要补充的历史和对比路径。

入口为 **测试参数 → 公共参数 → 曲线坐标**。`CommonParamView` 使用 `CommonParameterRegion` 导航到 `CurvilinearView`；工位页签不再包含曲线项。无工位也能配置曲线，切换工位或页面不会重建类型草稿。

## 页面与保存

- 首次进入列表为空，不自动生成或保存任何类型。已有保存文件按原样加载；空库仍保持为空。
- 左侧支持搜索、新建、复制、重命名、草稿筛选和撤销。新建默认“空白配置”，无轴和 Series；也可主动选择 LIV、IRVR、EA、SOA、SPECTRUM 模板，确认后仅创建该类型草稿，取消不创建任何内容。IRVR 模板包含反向电压 (V) X 轴、反向电流 (μA) Y 轴和 `reverseCurrent` Series，默认自动范围。
- X/Y 轴分别新增，支持同侧多轴、位置、标题、颜色、自动/手动范围、主刻度间隔、数字格式、次刻度、文字和网格可见性。
- 每条 Series 独立选择 X/Y 轴，配置数据键、名称、颜色、粗细、线型、标记、不透明度和可见性。删除被使用的轴时先迁移绑定。
- 中间使用真实 ScottPlot 渲染示例数据。范围或格式输入无效时保留输入、暂停更新预览并阻止保存。
- **保存配置**（Ctrl+S）保存当前类型并通知所有引用图表；顶层“保存全部”仍用于原有测试参数和工位配置。未保存草稿不会影响首页。
- **图表应用**选择首页 LIV、首页光谱各自使用的已保存类型；点击“保存应用关系”才生效，取消不会改变实际图表。这是公共的显示映射，不按工位存储。
- 导出包含已保存的类型参数和应用关系，不包含草稿或测量数据。各类型最多 100 根轴、100 条 Series，库内最多 100 个类型。
- 配置文件为 `%LocalAppData%/Pss/Storage/PlotTypes`，沿用 `FileOperation.LocalStorage` 的临时文件替换写入方式。配置版本冲突或保存失败会保留草稿和原有生效参数。

## MVVM 与主题

`CurvilinearViewModel` 是独立的 `BindableBase + INavigationAware`，不继承工位页面基类。编辑对象使用 `SetProperty`、`ObservableCollection`、`IDataErrorInfo`，交互使用项目已有 CommunityToolkit 命令和 HandyControl 事件适配；视图代码后置只有 `InitializeComponent`。

`PlotTypeConfigurationService` 由应用 `Store.AppContext.PlotTypes` 持有。配置模型不包含 WPF 控件、Brush、ScottPlot 轴或测量数组。`OperationPlot` 和 `ConfiguredPlotRenderer` 负责视图转换、中文字体、绘图及控件生命周期，延续原有可见区域延迟创建和合并刷新。

界面使用现有语义主题资源，以 `SurfaceBrush`、`SurfaceAltBrush`、`ControlBrush` 和 `AccentSoftBrush` 的背景色区分面板、输入区和选中项，不使用面板描边或分隔线。键盘焦点也通过背景色提示；图中的坐标轴和网格线仍按配置绘制。深浅主题切换保留草稿和预览视口。窄窗口通过外层滚动区域保留全部控件的可访问性；属性面板和 Series 表分别滚动。

布局压缩为“类型列表 / 190 宽坐标轴列表 / 预览与 Series”，取消重复页面标题、独立缩放工具条、底部常驻说明。顶部保留图表应用与保存；类型标题旁“更多”收纳重命名、复制、撤销和导出。缩放通过图中滚轮完成，自适应保留在预览标题旁。

点击坐标轴或 Series 名称打开右侧属性抽屉，图表属性按钮打开图表页。抽屉是根 Grid 上的叠加层，不占布局列；删除轴放在当前轴属性标题旁。阴影放在不包含任何子控件的背景 Border 上，文本和表单是它的兄弟元素，不进入 Effect 位图。`PlotOverlayFocus` 仅负责打开后的焦点和关闭后的焦点返回。Esc 收起抽屉，关闭后即可查看完整图表。

## 实际图表引用

首页图表提供共享配置服务、业务应用键和本图测量数据，由公共映射解析配置 ID。例如：

```xml
<uc:OperationPlot ConfigurationService="{Binding PlotTypes}"
                  UsageKey="{Binding PlotUsageKey}"
                  ConfigurationId="{Binding PlotConfigId}"
                  Series="{Binding Series}"
                  Surface="{DynamicResource SurfaceBrush}"
                  AxisBrush="{DynamicResource TextSecondaryBrush}"/>
```

```csharp
// 自定义调用方也可通过非空 PlotConfigId 显式覆盖公共映射。
// EA 类型的某条 Series 配置 SourceKey = "curve1"。
chart.PlotConfigId = "EA";
chart.Series = new[]
{
    new OperationCurveSeries("测量结果", xValues, yValues) { SourceKey = "curve1" }
};
```

配置 ID 区分大小写，创建类型时规范为大写。SourceKey 是稳定数据标识，与显示名称分离。多条 Series 可以引用同一数据键；缺少数据键时不会按顺序猜测，实际图表会显示缺少的数据键。旧 LIV 标准名称和单条光谱数据有窄范围兼容适配。

首页 `liv` 图表的 `PlotUsageKey` 为 **LIV**，`spectrum:*` 为 **SPECTRUM**；`PlotConfigId` 默认为空，由“图表应用”选择目标配置。非空的显式配置 ID 优先于公共映射。测量提交方法使用 `power`、`voltage`、`intensity` 数据键；实际内置 LIV/OSA Action 尚未实现扫描回填。对比和历史显示层会传递配置字段，但当前 `RecordMeasurement` 创建历史元数据时没有复制这两个字段，新增自定义业务类型或使用显式覆盖时应按开发指南第 6.8 节补齐。EA/SOA 目前作为可复用模板，具体消费者按上例提供对应的数据键；增加新的可选业务场景时，在 `PlotUsage.All` 注册数据契约并由业务图传入相应 UsageKey。新增类型不会自动创建业务图表。

配置首页 LIV 的步骤：新建一个类型（可选择空白，也可使用 LIV 模板），例如 ID 为 **MY_LIV**；添加 X/Y 轴及 Series，按下表设置数据键，然后保存类型。打开“图表应用”，将“首页 LIV”选择为 **MY_LIV**，保存应用关系。类型名称可以随意修改。

| 实际数据 | 配置 Series 的数据键 | 模板默认轴 | 可修改内容 |
| --- | --- | --- | --- |
| 光功率 | `power` | X=`x1` 电流，Y=`y1` 光功率 | X/Y 轴选择、线条样式 |
| 正向电压 | `voltage` | X=`x1` 电流，Y=`y2` 电压 | X/Y 轴选择、线条样式 |

可以增加任意 X/Y 轴后重新绑定；两条 Series 不必共用同一根 X 轴。只显示光功率时可仅保留 `power` Series。应用关系校验会阻止引用未保存类型、没有可见 Series 的类型，以及业务图无法提供的数据键；已经应用的类型保存时同样校验。修改关系和修改类型使用独立版本号，失败不替换生效配置。

应用关系与类型保存在同一份 `PlotTypes` 文件中，`UsageBindings` 存储业务键 → 配置 ID。选择“基础样式”存为空字符串。旧文件没有映射时兼容同名配置（LIV → LIV、SPECTRUM → SPECTRUM）；此兼容不会创建任何类型。新建不同 ID 的配置通过界面选择即可，不需要修改代码。

首页开启 `UseBasicStyleWhenMissingConfiguration="True"`：尚未创建对应类型时继续按基础样式显示测量数据，不向配置库写入模板。类型或应用关系保存后立即更新实际图。该回退仅用于成功加载但缺少类型的情况；文件损坏或读取失败仍明确报错。其他使用者默认严格检查配置 ID，可自行选择是否启用回退。

每个实际图表创建自己的轴和 Scatter。自动范围基于该实例的数据；手动范围不会被后续数据刷新覆盖。保存类型时，当前可见图表重新应用配置；再次进入页面或滚入视口的图表读取最新版本。

## 验证

`BarChip.View.Tests/CurvilinearTests.cs` 涵盖初始空库、不隐式写入、取消模板、空白草稿、持久化、版本冲突、保存失败、草稿隔离、多轴增删和迁移、同配置多图独立数据、固定主次刻度、实际 WPF 控件绑定、主题切换、Prism 公共参数子导航，以及首页从基础样式切换到保存的光谱/LIV 配置。LIV 使用 `OperationRunData.RecordLiv` 提供的真实数据键验证各 Series 的独立 X/Y 绑定。新增验证抽屉不挤占预览布局、应用关系下拉绑定、空白配置使用任意 ID 关联实际 LIV、取消关系编辑、多个图响应映射变更、历史数据键兼容、应用关系重启恢复及保存失败回滚。

```powershell
dotnet run --project BarChip.View.Tests/BarChip.View.Tests.csproj -- --filter TestCurvilinear
```

设置 `BAR_PLOT_PREVIEW_DIR` 可输出 1366×768、1920×1080、深浅主题、弹层及首页应用结果的真实 WPF 截图。测试只使用临时配置文件和模拟数据，不启动设备。截图尺寸以 WPF 布局单位为准；未修改系统 DPI 设置。
