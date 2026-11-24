# Vf 电压测量点接入说明

计量点条件页现已采用[计量点工作台](计量点工作台说明.md)。下文“电压卡片”对应工作台中的 Vf 类别，条件 DTO、`VoltageMeteringViewModel` 和独立来源保持一致；显示布局以工作台的表格及详情模板为准。

本文以“Vf 电压计算”为完整案例，说明如何把一个新的测量结果集合接入测试条件、参数分档、合格判断、结果快照、存储和 CSV 指标目录。

本文使用当前项目中的名称 `StationCondition.VoltageCondition`。早期讨论中的 `VfCondition` 指的是同一用途的属性，实际接入时统一使用 `VoltageCondition`，不要同时维护两个属性。

核对日期：2026-10-31。本次仅编写说明文档，没有执行文中的业务代码修改。下文的“已存在”表示已经核对到对应代码，不代表已经完成构建、运行或实机验证。

## 一、接入目标与当前进度

完成接入后应满足：

- 测试条件配置几个 Vf 点，参数分档和合格条件就提供几个对应的电压候选项。
- 指定电流和指定功率两种模式下的 Vf 点都参与展开。
- 尚未计算结果时，也能提前配置分档和合格规则。
- 配置点改名、修改参数或调整顺序后，仍通过稳定身份关联结果。
- 业务算法提交电压后，现有公共机制负责判断、快照和集合存储。

本例接通配置与结果链路。实际电压计算、曲线插值及 Ith 修正算法由业务代码提供。

当前代码的进度如下，手动实现时先核对已有成员，不要重复添加：

| 内容 | 当前状态 | 本文处理方式 |
| --- | --- | --- |
| `VfPoint` 结果类型 | 已存在 | 给出完整参考代码及字段含义 |
| `ResultItem.VfPoints` | 已存在 | 核对集合特性和稳定 Id |
| `VoltageCondition` 条件类型 | 已存在 | 核对与现有卡片的数据结构一致 |
| `StationCondition.VoltageCondition` 来源属性 | 已存在，没有默认初始化 | 给出推荐完整写法 |
| 电压卡片绑定独立条件 | 已存在 | 解释替换位置和旧入口含义 |
| 显式接收运行点的 `RecordPoint` 重载 | 尚未添加 | 给出待手动添加的代码 |
| “复制计量条件”包含独立电压条件 | 尚未补充 | 给出待手动修改的位置和代码 |
| Vf 业务计算与运行验证 | 本例不提供实际算法 | 给出调用方式及验证步骤 |

## 二、配置点和结果点是什么关系

配置条件和测量结果是两类数据：

| 数据 | 保存位置 | 内容 |
| --- | --- | --- |
| Vf 配置点 | `StationCondition.VoltageCondition.ConditionItems` | 名称、指定电流或功率、Ith 选项、`PointId` |
| Vf 测量结果 | `ResultItem.VfPoints` | 实际电压、对应配置点的 `PointId` |

两者通过相同的 `PointId` 关联：

```text
配置点：Vf0
PointId = A
指定电流 = 100 mA
         ↓ 业务算法计算
结果点：
PointId = A
Voltage = 1.85 V
```

点名称、列表下标和显示序号都不是身份。使用 `List<VfPoint>` 可以让每个电压结果同时携带点身份，直接复用现有光谱结果的处理机制。

点身份遵循以下规则：

- 新增点时，由配置基类生成新的 `PointId`。
- 改名、编辑参数和调整顺序时，保留原 `PointId`。
- 删除后重新添加，即使名称相同，也属于一个新点。
- 结果点不随机生成身份，由统一写入器从运行计划复制 `PointId`。

### 三种数量需要区分

假设配置两个 Vf 点，那么配置点数量为 2，两个判断页面各提供两个电压候选项。

如果只成功提交一个结果，实际结果集合中可以只有一个元素。页面仍然保留两个配置候选；读取未提交结果的点时，判断返回缺测或无效结果。

**页面候选数量来自测试条件，实际结果数量来自成功提交的结果。框架不会为了凑齐数量向结果集合填零。**

## 三、“移除混合计量列表中的 Vf 入口”的具体含义

### 1. 原来的配置位置

原来的卡片通过下面的代码获取 Vf 条件：

```csharp
condition.GetOrCreateCondition(
    DataType.Vf,
    BarChip.Language.LangService.Instance
        .GetValue("UiVfVoltageCalculation"));
```

`GetOrCreateCondition` 在 `MeteringCondition.Items` 中查找 `Type == DataType.Vf` 的项，不存在时新建。

原结构如下：

```text
StationCondition
└─ MeteringCondition
   └─ Items
      ├─ ConditionItem：Type = Ith
      ├─ ConditionItem：Type = Rs
      ├─ ConditionItem：Type = Po
      └─ ConditionItem：Type = Vf
         └─ ConditionItems
            ├─ Vf0
            └─ Vf1
```

### 2. 本例采用的配置位置

Vf 改为保存在明确的工位属性上：

```text
StationCondition
├─ MeteringCondition
│  └─ Items：继续保存其他计量卡片的条件
└─ VoltageCondition
   └─ ConditionItems
      ├─ Vf0
      └─ Vf1
```

页面上的电压卡片继续保留，只把它编辑的数据改为 `station.VoltageCondition`。

这样就可以像现有 `SpectralCondition` 一样，直接使用公共属性上的 `PointSource` 声明。当前来源目录不会自动从混合列表里按 `DataType` 筛选某一张卡片。

### 3. 哪些内容需要保留

- 保留电压卡片及原来的 XAML。
- 保留 `VoltageMeteringViewModel`，继续处理指定电流、指定功率和 Ith 选项。
- 保留 `DataType.Vf`，用于描述业务类型及生成默认点名。
- 保留 `GetOrCreateCondition`，其他计量卡片仍然使用它。
- 电压卡片停止调用 `GetOrCreateCondition(DataType.Vf, ...)`。

### 4. 已保存的旧 Vf 配置

本例按项目约定使用新结构，不增加旧配置迁移或双写逻辑。

可以使用新型号录入 Vf 条件。如果继续使用已有型号，则在关闭程序后，从该型号参数 JSON 的 `MeteringCondition.Items` 中清理原来的 Vf 那一项，再从页面重新录入新的电压条件。

当前 `DataType.Vf` 的枚举数值为 `4`；当前默认序列化为数字时，对应 `Type = 4`。核对类型后只清理 Vf 项，保留其他卡片数据。这个清理会舍弃旧入口中的 Vf 配置，不会把旧点身份或参数复制到新字段。

本次编写文档没有清理任何用户配置文件。

## 四、步骤 1：定义 Vf 结果点

位置：[BarChip.Common/Models/VfPoint.cs](../BarChip.Common/Models/VfPoint.cs)。当前已存在，完整参考代码如下：

```csharp
namespace BarChip.Common.Models;

/// <summary>
/// 保存一个 Vf 配置点对应的电压结果。
/// 点身份由结果写入器从本次运行计划复制。
/// </summary>
public sealed class VfPoint : ResultPointBase
{
    /// <summary>
    /// 电压，单位为 V；null 表示尚无有效结果。
    /// </summary>
    [Grade("电压", Id = "voltage", Unit = "V")]
    [ExportName("Vf", Id = "voltage", DisplayName = "电压", Unit = "V")]
    public double? Voltage { get; set; }
}
```

继承的 `ResultPointBase` 已经提供 `PointId`，不要重复声明，也不要给结果点的身份添加 `Guid.NewGuid()` 初始化。

`Voltage` 使用可空数值类型：`null` 表示缺测，`0` 表示实际得到零。`Grade` 声明可以参与判断的指标，`ExportName` 声明可以在 CSV 模板中选择的字段及默认导出名称。

## 五、步骤 2：在 ResultItem 声明集合

位置：[BarChip.Common/Models/ResultItem.cs](../BarChip.Common/Models/ResultItem.cs)。在 `ResultItem` 类内部添加以下成员；当前已经存在：

```csharp
/// <summary>
/// 当前芯片在各个 Vf 配置点上的电压结果。
/// </summary>
[Grade("Vf电压", Id = "vf")]
[NotMapped, JsonIgnore]
public List<VfPoint> VfPoints { get; set; } = [];
```

该文件已经引用 `System.ComponentModel.DataAnnotations.Schema` 和 `Newtonsoft.Json`。

| 声明 | 作用 |
| --- | --- |
| 集合的 `Grade.Id = "vf"` | Vf 结果集合的稳定身份 |
| 指标的 `Grade.Id = "voltage"` | 集合内部电压指标的稳定身份 |
| `NotMapped, JsonIgnore` | 通过现有 `MeasurementData` 保存集合 |
| `ExportName("Vf")` | 声明可导出字段及默认名称 |

不要给 `VfPoints` 添加独立的 `JsonColumn`。现有 `MeasurementPayload` 会发现它，并把结果放入固定的 `MeasurementData` JSON 列。

集合 Id、来源 Id 和指标 Id 是不同层次的身份。这里集合和来源都取 `vf`，指标取 `voltage`；名称不必与 C# 属性名相同，但发布并产生数据后应保持稳定。

## 六、步骤 3：定义电压配置容器并声明来源

### 1. 定义 VoltageCondition

位置：[BarChip.View/Conditions/VoltageCondition.cs](Conditions/VoltageCondition.cs)。当前已存在：

```csharp
using BarChip.View.Enums;

namespace BarChip.View.Conditions;

/// <summary>
/// Vf 电压计算条件，保存指定电流或指定功率下的配置点。
/// </summary>
public sealed class VoltageCondition : ConditionItem
{
    /// <summary>
    /// 初始化电压条件的标题和业务类型。
    /// </summary>
    public VoltageCondition()
    {
        Title = BarChip.Language.LangService.Instance
            .GetValue("UiVfVoltageCalculation");

        Type = DataType.Vf;
    }
}
```

`ConditionItem` 已经提供可通知变化的 `ConditionItems` 集合和集合替换通知，不需要再新建第二个点列表。

当前电压卡片创建的配置点类型为：

- 指定电流：`SingleConditionWithIth`。
- 指定功率：`CustomConditionItem`。

`SingleConditionWithIth` 继承 `CustomConditionItem`，两者最终都继承 `PointConditionBase`，已经具有稳定点身份、名称和属性通知。

### 2. 将配置容器添加到工位

位置：[BarChip.View/Conditions/StationCondition.cs](Conditions/StationCondition.cs)。在 `StationCondition` 类内部声明：

```csharp
/// <summary>
/// Vf 电压计算条件，同时作为 vf 结果集合的配置点来源。
/// </summary>
[PointSource("vf", nameof(ConditionItem.ConditionItems))]
public VoltageCondition? VoltageCondition
{
    get;
    set => SetProperty(ref field, value);
} = new();
```

当前项目启用了支持 `field` 的预览语法，并且其他条件属性也使用相同写法。你当前已有该属性，但没有最后的 `= new()`；初始化可以让新工位直接拥有空的电压条件容器，卡片中的 `??=` 仍可保留。

如果需要采用普通后备字段写法，可用下面这一个版本替换上面的声明，不要同时添加两个同名属性：

```csharp
private VoltageCondition? _voltageCondition = new();

/// <summary>
/// Vf 电压计算条件，同时作为 vf 结果集合的配置点来源。
/// </summary>
[PointSource("vf", nameof(ConditionItem.ConditionItems))]
public VoltageCondition? VoltageCondition
{
    get => _voltageCondition;
    set => SetProperty(ref _voltageCondition, value);
}
```

最重要的关联是：

```text
ResultItem.VfPoints：Grade.Id = vf
                      ↓ 默认来源也是 vf
StationCondition.VoltageCondition：PointSource.Id = vf
                      ↓
VoltageCondition.ConditionItems
```

两个 `vf` 必须一致。`SetProperty` 也要保留，以便替换整个配置容器时通知观察器重新订阅。

## 七、步骤 4：让电压卡片编辑独立配置

位置：[BarChip.View/ViewModels/MeteringConditionViewModel.cs](ViewModels/MeteringConditionViewModel.cs)。在 `OnStationChanged` 中准备数据：

```csharp
var condition = station.MeteringCondition ??= new Condition();
condition.Items ??= [];

// Vf 卡片与声明式来源编辑同一个配置对象。
var vfCondition = station.VoltageCondition ??= new VoltageCondition();
```

在原有 `Cards.AddRange` 的电压卡片位置使用：

```csharp
new VoltageMeteringViewModel(vfCondition),
```

替换原来的这一项：

```csharp
new VoltageMeteringViewModel(
    condition.GetOrCreateCondition(
        DataType.Vf,
        BarChip.Language.LangService.Instance
            .GetValue("UiVfVoltageCalculation"))),
```

其他卡片的创建代码保持原有实现。当前代码已经完成这个替换。

原来的电压卡片 XAML 编辑 `Condition.ConditionItems`。新的 `VoltageCondition` 继承 `ConditionItem`，数据接口一致，所以不需要为了这次来源接入再复制一份视图或控件模板。

### 此时先验证页面

完成结果、来源和卡片绑定后再启动程序，避免新增 Grade 集合还没有来源声明时触发来源校验。

在电压卡片中添加：

```text
Vf0：指定电流 100 mA
Vf1：指定功率 5 mW
```

打开参数分档规格和合格条件，两处都应出现两个电压候选。此时还没有计算电压也没有关系。

## 八、页面为何能自动同步点数

完整的候选目录生成过程如下：

```text
ResultItem.VfPoints 上的 Grade
    提供集合身份 vf 和名称 Vf电压
         +
VfPoint.Voltage 上的 Grade
    提供指标身份 voltage 和单位 V
         +
VoltageCondition.ConditionItems
    提供配置点身份、名称和条件
         ↓
StationMeasurementCatalogue
         ↓
参数分档规格 / 合格条件 / CSV 指标目录
```

示例目录：

```text
Vf电压
├─ Vf0 · 100mA
│  └─ 电压 / V
└─ Vf1 · 5mW
   └─ 电压 / V
```

两种模式的配置点都在同一个 `ConditionItems` 中，所以都会展开。候选数量由 `VoltageCondition.ConditionItems` 决定，不读取实际结果集合的长度。

现有 `PointSourceObserver` 负责监听配置集合增删、点属性变化、配置容器和集合替换。配置点和集合需要继续遵循现有通知约定，编辑时不要重建所有点并重新生成身份。

页面现有的两层启用保持不变：

- 左侧勾选指标：允许在右侧判断行中选择它。
- 右侧勾选判断行：决定该行是否参与实际判断。

新增配置点只增加候选项，不会自动替用户增加判断行。分档与合格条件各自保存启用状态和规则。

## 九、步骤 5：增加显式指定运行点的写入重载

位置：[BarChip.Flow/Operation/OperationRunData.cs](../BarChip.Flow/Operation/OperationRunData.cs)。当前只有依赖 `CurrentPoint` 的入口：

```csharp
data.RecordPoint(result => result.OsaPoints, measurement);
```

这个入口适合执行器设置当前点并逐点调用 Action 的场景。Vf 通常从一次 LIV 扫描得到的曲线中计算多个结果，因此需要显式接收运行点的重载。

保留原方法，在它附近添加下面的方法。当前文件已有 `System.Linq.Expressions` 和 `BarChip.Common.Models` 引用：

```csharp
/// <summary>
/// 将测量结果写入指定的运行配置点。
/// 配置点必须属于本次运行计划及目标结果集合的来源。
/// </summary>
/// <typeparam name="T">继承 ResultPointBase 的结果点类型。</typeparam>
/// <param name="collection">结果集合属性选择器。</param>
/// <param name="point">本次运行计划中的配置点。</param>
/// <param name="measurement">需要写入的结果对象。</param>
public void RecordPoint<T>(
    Expression<Func<ResultItem, List<T>>> collection,
    MeasurementPoint point,
    T measurement)
    where T : ResultPointBase
{
    ArgumentNullException.ThrowIfNull(point);

    lock (_curveSync)
    {
        EnsureChip();

        // 使用现有写入器校验来源、复制结果并关联点身份。
        PointResultWriter.Record(
            Result,
            PointPlan,
            collection,
            point,
            measurement);
    }
}
```

现有 `PointResultWriter` 会：

1. 验证配置点来自本次运行计划。
2. 验证配置点来源与结果集合一致。
3. 复制结果对象，并填写对应的 `PointId`。
4. 同点再次写入时替换原结果，不产生重复元素。
5. 校验数值，拒绝 NaN 和无穷大；可空指标允许使用 null 表示缺测。

不需要为 Vf 再编写专用写入器。不要通过伪造 `MeasurementPoint` 或临时设置 `CurrentPoint` 来绕过计划校验。

## 十、步骤 6：从业务算法提交 Vf 结果

### 1. 使用运行开始时冻结的配置

读取本次运行的 Vf 点：

```csharp
var points = data.PointPlan.Points("vf");
```

读取其中一个点的配置副本：

```csharp
var condition = point.Configuration<CustomConditionItem>();
```

指定电流点的实际类型是 `SingleConditionWithIth`，它继承 `CustomConditionItem`，因此以上读取同时适用于两种现有模式。

业务算法需要的信息如下：

| 内容 | 含义 |
| --- | --- |
| `condition.Value` | 指定电流值或功率值 |
| `condition.AddFunItem?.AddMode` | 指定电流或指定功率 |
| `SingleConditionWithIth.IthEnable` | 电流条件是否启用 Ith 修正 |
| `data.Result.Ith` | 已由业务算法得到的阈值电流；可能尚未有值 |

Ith 修正、曲线范围、插值规则和缺测处理由业务算法决定。本例不替算法假定阈值或填入默认测量值。

### 2. 一个完整的逐点提交方法

下面的方法可以放到负责处理 LIV 结果的 Action 类中。它本身不要求引用 `BarChip.View`，只使用 `BarChip.Common.Models` 和 `BarChip.Flow` 中的类型。

```csharp
/// <summary>
/// 根据本次运行冻结的 Vf 条件计算并记录电压。
/// </summary>
/// <param name="data">当前芯片的运行数据。</param>
/// <param name="calculateVoltage">
/// 业务计算函数；接收配置点并返回电压，null 表示缺测。
/// </param>
private static void RecordVfResults(
    OperationRunData data,
    Func<CustomConditionItem, double?> calculateVoltage)
{
    ArgumentNullException.ThrowIfNull(data);
    ArgumentNullException.ThrowIfNull(calculateVoltage);

    foreach (var point in data.PointPlan.Points("vf"))
    {
        // 得到独立配置副本，保留实际条件类型和点身份。
        var condition = point.Configuration<CustomConditionItem>();

        // 由业务算法计算指定条件下的电压。
        var voltage = calculateVoltage(condition);

        // PointId 由写入器从 point 复制，不在结果对象中生成。
        data.RecordPoint(
            result => result.VfPoints,
            point,
            new VfPoint
            {
                Voltage = voltage
            });
    }
}
```

这个方法需要先完成上一节的三参数 `RecordPoint` 重载。调用时机是当前 Chip 已开始、需要的 LIV 数据和算法输入已准备好之后、执行结果判断之前。

该方法逐点提交；计算中途抛出异常时，之前成功提交的点可能已经存在。生产执行仍应按现有异常处理停止或报告失败，不能把部分结果当成所有点都已完成。

### 3. 临时验证调用

在已经开始当前 Chip 的 Action 内，可以临时加入以下代码，验证两个配置点的结果写入。`RecordVfResults` 与调用代码放在同一个 Action 类中：

```csharp
var data = context.GetData<OperationRunData>();
var points = data.PointPlan.Points("vf");

if (points.Count != 2)
{
    throw new InvalidOperationException(
        "此验证示例需要两个 Vf 配置点。");
}

// 以下电压只用于验证关联，正式使用时替换为真实计算。
var demoVoltages = new Dictionary<Guid, double?>
{
    [points[0].PointId] = 1.85,
    [points[1].PointId] = 2.10
};

RecordVfResults(
    data,
    condition => demoVoltages[condition.PointId]);
```

成功后，`data.Result.VfPoints.Count` 应为 2，每个结果的身份与对应配置点一致。再次写入同一个点时数量保持不变，电压被更新。

验证结束后删除演示值代码，换成真实计算函数。不要把这些演示值当作正式测量结果。

### 4. 一次扫描与逐点执行的区别

本例推荐的业务过程是：

```text
执行一次 LIV 扫描
    ↓
得到电流、电压和功率曲线
    ↓
遍历本次运行的 Vf 配置点
    ↓
逐点计算并提交电压
```

此时 LIV Action 保持原有执行方式，不需要添加 `PointSource = "vf"`。添加该声明会让执行器针对每个 Vf 点重新调用整个 LIV Action。

如果以后新增独立的、每次只处理一个配置点的电压 Action，则可以声明 `PointSource = "vf"`，由执行器逐点调用。在该动作中使用原有两参数 `RecordPoint` 即可；不要再手动循环一遍所有点。

当前 `LivScanAction` 只生成演示曲线，并未完成这里的 Vf 业务算法。提交曲线与提交 `VfPoints` 是两个不同步骤。

## 十一、分档和合格判断如何取值

某个 Vf 点的规则目标为：

```csharp
var target = new GradeMetricTarget(
    MetricId: "voltage",
    CollectionId: "vf",
    PointId: configuredPointId);
```

实际读取顺序：

```text
集合身份 vf
    ↓
ResultItem.VfPoints
    ↓ 查找相同且唯一的 PointId
VfPoint
    ↓ 指标身份 voltage
Voltage
    ↓
比较规则范围
```

现有扩展方法可直接使用。在 Action 中按需要读取判定明细：

```csharp
var settings = context.GetStationSettings<IResultEvaluationSettings>();

var qualification = data.Result.EvaluateQualification(settings);
var grades = data.Result.EvaluateGrades(settings);

data.RecordEvaluation(qualification, grades);
```

调用代码需要 `using BarChip.Common.Models;`，并且 `data` 为当前 `OperationRunData`。脚本使用同样入口时，将现有脚本上下文的名称代入。

正常生产执行器已经在单颗 Chip 的所有动作完成后执行判定。只有需要提前计算明细时，才在自定义 Action 中额外调用上述方法。

| 功能 | 范围或行为 |
| --- | --- |
| 合格判断 | `Min ≤ Value ≤ Max` |
| 参数分档 | `Min ≤ Value < Max` |
| 未提交对应结果或电压为 null | 无效结果或缺测 |
| 实际电压为 0 | 按真实零值比较 |
| 右侧规则未勾选 | 不参与该项判断 |
| 启用规则引用已删除的配置点 | 配置校验报告目标不可用 |

不需要为 Vf 在分档或合格服务中增加专用取值分支。

## 十二、步骤 7：补齐型号复制

位置：[BarChip.View/Store/TestModelStore.cs](Store/TestModelStore.cs)。Vf 从混合计量列表独立出来后，需要让“复制计量条件”包含新的工位属性。

### 1. 修改 CopyCondition

找到：

```csharp
if (modules.HasFlag(ModelCopyModule.Metering))
    station.MeteringCondition = old.MeteringCondition;
```

替换成：

```csharp
if (modules.HasFlag(ModelCopyModule.Metering))
{
    station.MeteringCondition = old.MeteringCondition;
    station.VoltageCondition = old.VoltageCondition;
}
```

这个方法前面已经通过 `ConfigurationSnapshot.Capture` 得到独立的配置快照，这里沿用现有复制方式。

### 2. 修改可复制模块判断

在 `AvailableModules` 中，把计量条件判断改为：

```csharp
if (condition.StationConditions.Any(
        station => station.MeteringCondition is not null
                   || station.VoltageCondition is not null))
{
    modules |= ModelCopyModule.Metering;
}
```

原有 `ModelCopyModule.Measurements` 会扫描 `PointSource`，不需要为 Vf 增加来源枚举。复制分档、合格条件或相关模板时，现有测量来源依赖可以携带电压配置。

当前复制逻辑保留测量点 `PointId`，同时为新型号工位生成新工位身份。保留点身份能让复制过去的规则继续对应相同配置点，不要只给条件点随机换身份而不处理规则。

## 十三、快照、存储和 CSV

### 1. 快照

继续调用：

```csharp
var snapshot = data.Result.Snapshot();
```

现有 `DataSnapshot` 会深复制 `VfPoints`，不需要添加 Vf 专用复制分支。后续修改当前结果，不应影响已捕获的结果快照。

### 2. 结果存储

`VfPoints` 由 `MeasurementPayload` 自动进入 `MeasurementData`。载荷中的 Vf 部分类似：

```json
{
  "vf": [
    {
      "pointId": "11111111-1111-1111-1111-111111111111",
      "voltage": 1.85
    }
  ]
}
```

这只是结果载荷片段，不是需要用户手工创建的配置文件。实际载荷也可能包含其他声明集合。结果点使用这里的 `pointId`，不从当前配置列表下标推测身份。

### 3. CSV

模板通过 `ResultExportMetadata` 发现带 `ExportName` 的字段，从该特性取得字段 Id `voltage`、说明“电压”、单位 `V` 和默认导出名称 `Vf`。集合 `vf` 只用于定位测量点，不作为表头前缀；例如第一个点输出 `N_Vf0_条件`。仅有 `Grade` 的属性不成为导出选项；只有 `ExportName` 的字符串或日期属性也能导出。

之后需要在模板页面选择相应指标和点位并保存模板。指标自动进入目录，不代表已保存模板会自动增加输出列。

生产流程 CSV 节点已套用启动时冻结的型号模板。新增 Grade 集合不会自动添加 ExportName，也不改变结果列表固定格式的导出；接入前应核对 [CSV 文件模板说明](../FileOperation/Csv/DOCUMENT_TEMPLATE.md) 中的生产接入边界。

## 十四、步骤 8：按顺序验证

建议先验证候选目录，再验证写入和判断，最后验证复制与存储。

| 检查项目 | 操作 | 预期结果 |
| --- | --- | --- |
| 候选数量 | 配置一个电流点和一个功率点 | 两处判断页面各有两个电压候选 |
| 尚无结果 | 在测量前配置规则 | 可以正常选择配置点指标 |
| 配置增删 | 添加第三个点，再删除一个点 | 候选数量随配置变化 |
| 名称与参数 | 修改点名、电流或功率 | 显示更新，身份不变 |
| 列表重排 | 改变配置顺序 | 仍按原 PointId 读取电压 |
| 来源替换 | 替换条件容器或 ConditionItems | 重新订阅新对象，旧对象变化不再影响当前页 |
| 结果写入 | 提交两个点 | 结果中有两个对应身份的元素 |
| 写入顺序 | 先提交第二个点，再提交第一个点 | 判断仍对应正确点 |
| 重复写入 | 再次提交同一个点 | 更新结果，不增加重复元素 |
| 来源校验 | 用光谱点句柄写 Vf 集合 | 拒绝写入 |
| 计划隔离 | 用另一次捕获计划的点写入 | 拒绝写入 |
| 缺测 | 不提交一个点或提交 null | 启用规则按无效结果处理 |
| 零值与有限数 | 提交 0、NaN、无穷大 | 0 可判断，后两者被写入器拒绝 |
| 规则边界 | 数值等于上下限 | 合格用闭区间，分档用左闭右开区间 |
| 删除引用点 | 删除启用规则所引用的点 | 报告目标失效，不自动换绑其他点 |
| 保存重启 | 保存后重新打开型号 | 点身份、参数和规则关联保持一致 |
| 型号复制 | 分别复制计量条件或判断配置 | Vf 来源和规则关联正确 |
| 深快照 | 捕获后修改原结果 | 快照中的电压不变 |
| JSON 往返 | 保存并恢复 ResultItem | 电压与点身份保持一致 |
| CSV | 选择 Vf 列并保存、预览 | 表头和对应点电压正确 |

构建命令：

```powershell
dotnet build D:\git\Bar\BarChip.App\BarChip.App.csproj
```

构建通过后仍需实际检查 WPF 页面交互。验证使用仓库外临时方案或临时验证代码，完成后清理，不在仓库增加测试项目，也不要保留演示值写入逻辑。

本文未执行上述功能验证，不应把检查清单当作已通过的测试报告。

## 十五、常见问题排查

### 1. 只有 Vf电压分组，没有配置点

检查 `station.VoltageCondition?.ConditionItems.Count`。确认电压卡片编辑的是该集合，而不是旧的 `MeteringCondition.Items` 中的 Vf 项。

来源为空或点集合为空时，没有点候选是正常现象。默认初始化条件容器不会自动创建测试点。

### 2. 提示结果集合缺少配置来源

检查集合的 `Grade.Id = "vf"` 与配置属性的 `PointSource("vf", ...)` 是否一致。来源特性应放在 `StationCondition` 的公共可读写属性上。

### 3. 页面可以选择，判断时没有结果

页面读取配置，判断读取结果。确认业务算法已经在当前 Chip 内对相应运行点调用 `RecordPoint`，并在判断之前完成提交。

只提交曲线不会自动填充 `VfPoints`。

### 4. 提示当前动作没有测量点上下文

原有两参数 `RecordPoint` 依赖 `CurrentPoint`。一次扫描后自行遍历多个 Vf 点时，使用显式传入 `MeasurementPoint` 的三参数重载。

### 5. 提示请先开始当前 Chip

`OperationRunData` 尚未进入当前芯片。正常生产由执行器调用 `BeginChip`；独立临时验证需要先建立芯片上下文。不要在正常 Action 内再次调用 `BeginChip`，它会清空当前芯片已有结果和曲线。

### 6. 改名或排序后规则错位

检查是否按列表下标手工关联结果，是否在编辑时重新生成 PointId，或者是否绕过写入器直接向结果集合追加对象。

### 7. 条件变化后页面不刷新

检查是否保留 ObservableCollection、点属性通知、条件容器属性的 SetProperty，以及 ConditionItems 替换时的通知。修改公开属性时不要绕过其通知入口。

### 8. 只复制计量条件后 Vf 丢失

检查 CopyCondition 的 Metering 分支是否包含 `station.VoltageCondition = old.VoltageCondition`。新增独立存储属性后，仅复制原 MeteringCondition 不会自动包含它。

## 十六、维护和后续扩展

### 1. 给现有 Vf 点增加指标

在 `VfPoint` 中增加带稳定 `Grade.Id` 的数值属性，并在业务结果对象中赋值。现有配置来源可以继续复用，一般不需要改公共目录、判断服务或快照服务。

新增指标会增加每个配置点下的候选指标数量，不会增加配置点数量。

### 2. 新增 Po、Bpo 等结果集合

沿用相同接入顺序：

1. 定义继承 ResultPointBase 的结果类型。
2. 用 Grade 声明结果指标。
3. 在 ResultItem 声明集合及稳定集合 Id。
4. 将对应配置集合通过 PointSource 暴露给工位来源目录。
5. 让业务页面与来源目录读取同一份配置。
6. 从运行计划读取配置点，通过 RecordPoint 提交结果。
7. 补齐其业务配置模块的复制处理。
8. 验证候选数量、身份关联、判断和存储。

若第二个结果集合共用已有来源，可显式指定集合的 `Grade.Source`。集合 Id 与来源 Id 此时可以不同，具体示例见 [从零接入测量集合](分档扩展与集合来源接入说明.md)。

### 3. 文档维护约定

- 当前专题统一使用 `VoltageCondition` 属性名；修改命名时同步修改示例和调用位置。
- 集合身份 `vf` 与指标身份 `voltage` 保持稳定。
- 新增配置来源时，确认配置通知、型号复制及运行计划都使用同一份数据。
- 验证完成后再更新验证记录，不把示例或待实施步骤写成已完成功能。

相关说明：[测量集合声明式机制](测量集合声明式接入方案.md)、[从零接入测量集合](分档扩展与集合来源接入说明.md)、[合格与分档 Action 接入](合格条件与分档Action接入说明.md)。
