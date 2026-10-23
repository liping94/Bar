# 结果分档配置交互原型

预览：同目录 `classification-config.html`，可直接在浏览器打开，无外部依赖。

WPF 配置页面现已实现，当前代码、使用方式和验证结果见 [分档配置实现说明](../classification-implementation.md)。以下保留原型阶段的设计记录，其中“建议”“尚未实现”等描述只代表设计时的状态。

HTML 作为交互设计参考保留；集合版 HTML 的本机保存使用独立的浏览器 localStorage 键 `barchip.classification.html-prototype.collections.v2`。正式 WPF 页使用当前工位的实际配置，通过“保存全部”写入参数文件。

## 已核对的项目结构

- `ClassificationView.xaml`：`Settings.Rules`、`AvailableMetrics`、`SelectedMetric`、`IsEnabled`、十个 `Ranges`，表头绑定 `Settings.Grades[0..9]` 的编号、颜色和名称。
- `ClassificationViewModel`：继承 `StationPageViewModel`，目前未实现上述成员。
- `StationPageViewModel`：继承 Prism `BindableBase`，实现 `INavigationAware`，通过 `OnStationChanged` 响应工位导航。
- 命令沿用项目中的 `CommunityToolkit.Mvvm.Input` / `[RelayCommand]`，不引入第二套 WPF MVVM 框架。
- `ResultItem` 与 `Classification` 目前均为空。HTML 中的 Ith、Iop、Vop、Pout 等是建议的示例字段，不是已存在的模型字段。
- `ConditionBase.Classification` 已声明，但 `StationCondition` 没有继承 `ConditionBase`，当前工位保存链没有连接到该配置。

## 界面与交互

左侧只展示有 `[Grade(displayName)]` 的属性，三列分别为属性名、展示名、是否启用。前两列只读，展示名包含示例单位，不增加 GradeAttribute 的参数。集合属性作为分组，按光谱测试配置展开点位，每个点下面列出带 Grade 的数值叶子；集合与点位节点不作为数值判断项。

右侧保留十档表格。每行一个判断项，独立启用；每档分别配置 Min / Max，表头支持改名称与颜色。左侧勾选只改变下拉候选集合，不自动添加规则行。

| 操作 | 原型行为 |
| --- | --- |
| 勾选属性 | 所有判断项下拉框立即增加该候选项。 |
| 取消勾选未引用属性 | 下拉框立即移除该候选项。 |
| 取消勾选已引用属性 | 保留规则的属性键和原范围；显示已停用提示，禁用范围输入，启用规则必须处理后才能保存。 |
| 重新启用属性 | 根据属性键恢复原选择与范围。 |
| 更换判断项 | 清空该行十档范围，防止旧单位的数值被直接用于新属性。 |
| 停用判断行 | 保留配置，不参与保存时的有效规则校验。 |
| 全部停用属性 | 候选集合为空；保留所有规则，提示启用属性，禁用添加。 |
| 保存全部 | 校验启用规则的引用和有限数值、Min ≤ Max、档位名称；仅保存 HTML 预览数据。 |
| 切换主题 | 保持当前编辑内容，只切换现有深浅调色板。 |

本阶段不决定区间开闭、相邻档边界归属、跨行 AND/OR、重叠档位优先级、无匹配结果或缺失测量值的处理，也不演示真实分档判定。示例范围相接，仅用于界面预览。

## WPF 落地契约（建议，尚未实现）

### Model 与元数据

```csharp
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class GradeAttribute(string displayName) : Attribute
{
    public string DisplayName { get; } = displayName;
}

// ResultItem 属性示例
[Grade("阈值电流 / mA")]
public double? Ith { get; set; }
```

元数据服务递归扫描 ResultItem 的公共、可读、非静态、非索引属性并读取 GradeAttribute；缓存类型结构，不在 View 或每次勾选时反射。集合成员识别元素类型，结合配置点位展开；数值成员生成叶子。Min/Max 只适用于可比较的数值叶子；不支持的非数值叶子给出配置诊断，不悄悄转换字符串。递归需设置循环引用检测和深度上限，string 不按 IEnumerable 集合展开。

`GradePropertyItem : BindableBase` 暴露 `PropertyName`、`DisplayName`、`IsEnabled`。展示信息来自特性；启用状态属于当前工位配置。新增带 Grade 的属性默认未启用，避免模型升级后自动参与分档。

持久化 `EnabledMetricKeys`、十个 `Grades` 与 `Rules`。规则持久化 `MetricKey`、`IsEnabled`、十个范围；单值属性以属性路径为键，集合叶子以集合路径、稳定 PointId、成员路径共同识别。展示名、PropertyInfo、委托、ICollectionView 和 UI 选择包装不进入配置文件。属性改名需显式迁移；属性或点位消失时保留旧键并提示处理。

### ClassificationViewModel

保持 `ClassificationViewModel : StationPageViewModel`，新增：

| 成员 | 用途 |
| --- | --- |
| `Settings` | 当前工位的 `Classification` 配置。 |
| `GradeProperties` | `ObservableCollection<GradePropertyItem>`，完整带特性的属性列表。 |
| `GradeNodes` / `VisibleGradeNodes` | 树节点与当前展开的行，包含分组、点位、叶子；节点提供 Depth / IsExpanded / Children。 |
| `AvailableMetrics` | 稳定的 `ObservableCollection<GradePropertyItem>`，仅包含已启用项，使用与左表相同的对象实例。 |
| `AddRuleCommand` / `RemoveRuleCommand` | 管理规则行。 |
| 原有颜色相关命令 | 继续对接 HandyControl ColorPicker 与表头 Color。 |
| 引用与范围校验状态 | 提示停用或缺失属性、无选择、无效范围。 |

订阅 `GradePropertyItem.PropertyChanged`，在 `IsEnabled` 变化时增删 `AvailableMetrics`，同步 Settings 的启用属性键。使用 UI 线程更新集合，切工位时解除旧订阅；清空工位时清理视图状态。改变任一配置项时调用 `AppContext.NotifyStationConfigurationChanged(station.Id)`，由父页面显示未保存状态。

### 保留现有 SelectedMetric 绑定，避免候选移除时丢失键

```xml
<ComboBox
    ItemsSource="{Binding DataContext.AvailableMetrics,
        RelativeSource={RelativeSource AncestorType=DataGrid}}"
    DisplayMemberPath="SelectionLabel"
    SelectedItem="{Binding SelectedMetric, Mode=TwoWay,
        UpdateSourceTrigger=PropertyChanged}"
    IsEnabled="{Binding IsEnabled}" />
```

`SelectedMetric` 是行 ViewModel 的 UI 包装，不是持久化标识。真正的 `MetricKey` 独立保存。候选集合移除选中项时，WPF 会向选择绑定回写 null；该回写不得清空 `MetricKey` 或范围。用户主动选择有效候选才更新 `MetricKey`，仅在键变化时清空范围。

集合刷新时根据 `MetricKey` 重新解析 SelectedMetric；重新启用时恢复到同一元数据实例。暂不可选时，通过额外的只读提示/覆盖占位显示属性原名与状态，不能将停用对象重新加入 AvailableMetrics。HTML 中不可选的占位 option 只表达这个展示状态。

### 配置归属与保存

建议在 `StationCondition` 新增 `Classification` 属性，避免改变其现有基类结构。`OnStationChanged` 将 `station.Classification` 接入 Settings，不私建脱离 AppContext 的持久化副本。反序列化补齐空集合、十档定义及每行十档范围。

继续使用 `TestSettingViewModel.SaveDataCommand` 的统一保存入口。落地时需将分档有效性检查接入父级保存前验证；不要仅设置子页面 CanSave，而让“保存全部”绕过错误。HTML 中的“保存全部”只是此入口的预览替身，不代表 WPF 保存链已经接通。

### 主题与布局

颜色一一对应 `BarChip.Share/Themes/Dark.xaml`、`Light.xaml`，使用 `Setting.xaml` 的语义 Brush 名称。默认深色，强调色 `#6269B0`，字体 Microsoft YaHei UI，容器圆角 8、按钮圆角 4。

正式 XAML 中颜色全部使用 `DynamicResource`，以支持 ThemeService 原地切换；模板及不会变化的样式使用 `StaticResource`。保持 DataGrid、CheckBox、ComboBox 和现有范围模板，业务逻辑不放入 code-behind。

桌面并排显示两区域；分档表宽度不足时只在表内横向滚动，判断项列固定。HTML 窄窗口将属性列表放在表格上方，页面本身不横向溢出。

## 集合展开：按光谱测试配置生成每点属性

用户已明确：测试点完全按照测试参数的光谱配置设置。因此数据源取当前工位的 `Station.SpectralCondition.ConditionItems`。它提供点数、点身份和显示条件；不从可能尚未生成的 `ResultItem.OsaPoints` 读取点数，也不在分档页维护第二份点位配置。

现有 `OperationExecutionService.SpectralPoints(station)` 正是将该集合映射为运行快照，可以统一这份点位来源。当前 `OperationSpectralPoint.Key` 使用 `spectrum:{Position}`；`ConditionBaseItem` 只有 Name、Index 等字段，尚无持久化 Guid 身份。Name 可能重复，Index / Position 可能因插入或重排改变，均不应冒充稳定 PointId。

```csharp
public class ResultItem
{
    [Grade("光谱点")]
    public OsaPoint[] OsaPoints { get; set; } = [];
}

public class OsaPoint
{
    public Guid PointId { get; set; } // 必须沿用对应配置点的 ID

    [Grade("中心波长 / nm")]
    public double? CenterWavelength { get; set; }

    [Grade("峰值功率 / dBm")]
    public double? PeakPower { get; set; }
}
```

配置三个光谱点、元素类型有两个 Grade 数值属性时，展开为六个候选叶子：

```text
光谱点 OsaPoints[]
  光谱点 1 · 20 mA [0]
    CenterWavelength   中心波长 / nm  ☑
    PeakPower          峰值功率 / dBm ☐
  光谱点 2 · 40 mA [1]
    CenterWavelength   中心波长 / nm  ☑
    PeakPower          峰值功率 / dBm ☐
  光谱点 3 · 60 mA [2]
    CenterWavelength   中心波长 / nm  ☑
    PeakPower          峰值功率 / dBm ☐
```

每个勾选的叶子产生独立下拉候选：`光谱点 1 · 中心波长 / nm`、`光谱点 2 · 中心波长 / nm`、`光谱点 3 · 中心波长 / nm`。启用只改变下拉源，不自动新增分档行；原型初始预置三条中心波长规则以展示效果。各行范围独立，各点分档结果如何合并仍属于后续算法语义。

### 元数据和实例分离

1. 反射元数据回答“这个类型有哪些带 Grade 的成员”，例如 `OsaPoints[*].CenterWavelength`。
2. 集合点位提供器回答“当前配置有哪些实例”，例如三个 ConditionItems。
3. 展开服务做两者组合，得到每个点的 GradePropertyItem。单值属性直接生成一个叶子。
4. ViewModel 将启用叶子投影到 AvailableMetrics。View 只绑定树行、缩进、展开状态和命令。

推荐为集合配置专用提供器注册，例如 `IGradeCollectionSource` 将 `nameof(ResultItem.OsaPoints)` 映射到光谱配置，而不是让 Common 中的 ResultItem 或 GradeAttribute 依赖 View 项目的 StationCondition。原型中的三点是假配置，用于演示这份来源；没有读取用户真实工位参数。

### 区分显示路径和持久化目标

| 用途 | 例子 |
| --- | --- |
| 属性名 | `CenterWavelength` |
| 当前显示路径 | `OsaPoints[0].CenterWavelength`，数组下标从 0 开始。 |
| 下拉显示名称 | `光谱点 1 · 中心波长 / nm` |
| 稳定目标 | `{ CollectionPath: "OsaPoints", PointId: "…", MemberPath: "CenterWavelength" }` |

正式模型建议用结构化 `GradeMetricTarget` 保存目标，不依靠任意字符串路径执行取值。HTML 为演示采用 `OsaPoints/{PointId}/{MemberName}` 字符串 Key；固定成员和 UUID 不会产生分隔符歧义。

PointId 在创建配置点时生成并持久化；读入旧参数时只补齐一次，发现重复则报错或执行明确迁移。复制点需新 ID，移动点保留 ID。PointId 要同步进入 OperationSpectralPoint 快照与 OsaPoint 测试结果，再通过 ID 定位结果中的对应元素。配置和结果数组顺序无需作为身份约束；缺失或重复结果 ID 必须返回明确的无效状态，不能用 0 或其他点的数值替代。

### 配置变化与现有规则

- 新增点：生成相应叶子，默认未启用；不复制其他点的范围。
- 删除点：叶子从候选移除，原规则键和范围保留并提示引用缺失，不自动绑定后移到相同下标的点。
- 调整顺序：更新显示下标，规则按 PointId 继续引用原点，范围保持。
- 修改名称或显示条件：重新生成 SelectionLabel；身份不变。若激励条件发生实质变化，正式实现应标记关联规则待复核。
- 空点集：显示“尚未配置光谱点”，单值属性仍可配置。
- 测试尚未开始：只需要配置点描述，无需构造假测量值或实例化结果数组。

绑定当前工位时订阅 ConditionItems 的集合变化，切换工位时解绑旧集合；已有点位名称 / 值目前并不都实现属性通知，正式实现还需要通过点编辑 ViewModel 的变更事件或现有配置通知刷新元数据，不能只监听 CollectionChanged。

如果暂不引入 PointId，按下标的最小方案只能保证在点位结构固定时匹配；任何增删重排都必须使相关规则失效并要求重新确认，不能声称重排仍安全。当前原型演示推荐的稳定 ID 方案。
