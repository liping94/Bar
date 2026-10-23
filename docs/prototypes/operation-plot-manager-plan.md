# 曲线类型配置与实际图表引用方案

配置对象是可复用的曲线类型，例如 LIV、EA、SOA。一份类型配置定义坐标轴、Series 绑定和显示样式；任意实际图表通过配置 ID 引用它，再提供自己的运行数据。

本方案替换此前按“工位 + 图表实例”保存配置的设计。工位、测试点、Chip 和具体 ScottPlot 控件都不属于类型配置的身份。

## 1. 界面

- 左侧是扁平的类型列表：LIV 特性曲线、EA 曲线表、SOA 曲线表，显示名称、配置 ID 和保存状态。
- 右侧编辑选中类型：自由新增 X/Y 轴，设置标题、颜色、位置、范围、刻度；添加 Series，设置数据键、绑定 X/Y 轴、线色、粗细、线型。
- 支持新增、重命名、复制类型、搜索、撤销修改、保存配置和导出已保存类型。
- 修改保留为草稿，切换类型后可继续编辑。保存后形成供实际图表引用的配置版本。
- 当前页面只管理类型参数。使用哪套配置，由实际图表所在页面或其 ViewModel 决定。

预览使用示例数据。EA、SOA 的默认轴与曲线是通用外观示例，不代表已确认的业务单位、测量规则或数据源。

## 2. 共享配置与实例数据

```text
曲线类型配置库
  LIV：Axes + Series + 图例 / 默认标题
    ├─ 实际图表 A：ConfigId = LIV，传入 A 的测量数据
    └─ 实际图表 B：ConfigId = LIV，传入 B 的测量数据
  EA：Axes + Series + 图例 / 默认标题
    └─ 实际图表 C：ConfigId = EA，传入 C 的测量数据
  SOA：Axes + Series + 图例 / 默认标题
    └─ 按需由任意兼容图表引用
```

| 模型 | 字段 | 职责 |
| --- | --- | --- |
| PlotTypeConfiguration | ConfigId、Name、Revision、Parameters | 可复用类型定义；ConfigId 创建后稳定，不随改名改变 |
| AxisConfiguration | AxisId、Direction、Position、Title、Color、RangeMode、Min、Max、Ticks | 定义任意数量的 X/Y 轴；AxisId 在本配置内唯一 |
| SeriesConfiguration | SeriesId、SourceKey、XAxisId、YAxisId、Style、Visible | 定义一条曲线的数据键、坐标轴及样式 |
| PlotInstanceBinding | ConfigId、DataBindings、DisplayTitle（可选） | 实际图表选择配置，并把自己的数据映射到配置声明的数据键 |
| RuntimeCurveData | SourceKey、X[]、Y[] | 当前实例的测量数据，与共享配置分开 |

示例：LIV 配置中的 Series 使用 `power` 和 `voltage` 数据键，实际图表将自己的 Po、Vf 数组分别提供给这两个键。相同键在不同图表中对应不同数据。可以让多条 Series 共用同一个键，以不同轴或样式显示。

配置库不包含 StationId、ChipId、测量数组、控件引用或实例列表。Series 不通过显示名称或数组顺序匹配数据。缺失某个数据键时保留参数并显示暂无对应数据，避免误绑其他曲线。

## 3. 实际 WPF 接入（拟新增，尚未实现）

现有 `OperationPlot` 位于 `BarChip.View/Uc/OperationPlot.cs`，目前轴分配依赖 `RightAxis`，绘制时使用固定线宽并请求全图自动范围。接入时将这些显示规则交给类型配置。

1. 建立 `IPlotTypeConfigurationStore` / `IPlotTypeConfigurationService`，按 ConfigId 管理可复用配置，使用版本号校验和原子写入。
2. 为实际图表的 ViewModel 增加 `PlotConfigId`。在创建业务图表或实例自己的显示设置中选择该值，例如多个 LIV 图表都引用 `LIV`；不按工位复制配置。
3. 由业务适配层把现有 `OperationCurveSeries` 转换为逻辑数据键到 X/Y 数据的映射。现有 Name / RightAxis 不承担长期绑定标识。
4. `OperationPlot` 接收配置快照和本实例数据：先创建 Axes，再按 SourceKey 取数据，并按 XAxisId / YAxisId 绑定 Scatter。
5. 保存类型成功后发布 `PlotTypeConfigurationChanged(ConfigId, Revision)`。所有引用该 ID 的可见图表取得新配置并刷新；不可见图表在加载时读取最新版本。解除订阅或使用弱事件，保留现有视口延迟创建与 Dispatcher 合并刷新机制。
6. 新测量只更新当前实例的数据。自动范围按该实例对应轴的数据计算；手动范围、颜色、标题、刻度和线型保持配置值，不以全局 AutoScale 覆盖。

类型配置是共享定义。缩放、平移、临时视口和数据数组属于控件实例；渲染器不得把这些运行状态写回共享配置。配置更新由服务发布不可变快照，各图表的 ScottPlot 轴对象单独创建。

默认标题来自类型配置；实际页面如需“Chip 08 / 测试点 10 mA”等上下文，可以使用实例标题或卡片标题，不必新建同类配置。需要独立参数变体时，复制为新类型并让特定图表引用它。

## 4. 保存、导出与生效

```text
类型编辑草稿
  → 校验轴引用、数据键、数值和版本
  → 持久化类型配置
  → 发布 ConfigId 对应的变更通知
  → 所有引用该配置的实际图表用各自数据重新渲染
```

存储失败保持原来的已保存版本。草稿不影响使用方。历史、实时和对比图表只需携带所选择的 ConfigId，各自的数据仍然独立；默认使用当前已保存外观。

导出结构：`schemaVersion`、`configurationKind: plot-type-library`、`types[]`。每项包含 `configId`、`name`、`revision` 和 `parameters`，不含草稿、运行数组、工位地址或实例引用。

## 5. HTML 范围

`operation-plot-manager.html` 已改为类型列表与参数编辑器，默认包含 LIV、EA、SOA。可离线打开，使用独立的 `barchip.plot-types.v1` 本机存储，不把此前按工位保存的配置自动转换为共享类型。

HTML 实现类型增建、复制、改名、草稿切换、参数预览、保存和导出；无工位分组、实例目录或首页模拟面板。本次不修改 C# / XAML，真实图表的配置选择及共享刷新按上述方案接入。
