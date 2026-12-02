# Vf 电压测量点接入说明

Vf 是[计量点工作台](计量点工作台说明.md)中的一个计量类别。当前型号按工位保存 `MeteringCondition.Items`，Vf 点位于 `Type == DataType.Vf` 的条目的 `ConditionItems` 中。来源目录使用稳定标识 `vf` 读取这组点，供分档、合格条件、运行点计划和 CSV 使用。

实际电压计算、曲线插值及 Ith 修正由业务 Action 实现。本文说明怎样从一次扫描的结果按配置点提交电压。

## 二、配置点和结果点是什么关系

配置条件和测量结果是两类数据：

| 数据 | 保存位置 | 内容 |
| --- | --- | --- |
| Vf 配置点 | `StationCondition.MeteringCondition?.Find(DataType.Vf)?.ConditionItems` | 名称、指定电流或功率、Ith 选项、`PointId` |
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

## 三、工位配置结构

```text
StationCondition
└─ MeteringCondition
   └─ Items
      └─ ConditionItem (Type = Vf)
         └─ ConditionItems
            ├─ SingleConditionWithIth（指定电流）
            └─ CustomConditionItem（指定功率）
```

编辑时通过 `GetOrCreateCondition(DataType.Vf, title)` 获取类别，读取时通过 `MeteringCondition?.Find(DataType.Vf)` 查询。找不到类别时，运行点计划中的 `vf` 来源为空。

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
    public const string SourceId = "vf";

    /// <summary>
    /// 电压，单位为 V；null 表示尚无有效结果。
    /// </summary>
    [Grade("电压", Id = "voltage", Unit = "V")]
    [CsvTemplateField("Vf", Id = "voltage", DisplayName = "电压", Unit = "V")]
    public double? Voltage { get; set; }
}
```

继承的 `ResultPointBase` 已经提供 `PointId`，不要重复声明，也不要给结果点的身份添加 `Guid.NewGuid()` 初始化。

`Voltage` 使用可空数值类型：`null` 表示缺测，`0` 表示实际得到零。`Grade` 声明可以参与判断的指标，`CsvTemplateField` 声明可以在 CSV 模板中选择的字段及默认导出名称。

## 五、步骤 2：在 ResultItem 声明集合

位置：[BarChip.Common/Models/ResultItem.cs](../BarChip.Common/Models/ResultItem.cs)。在 `ResultItem` 类内部添加以下成员；当前已经存在：

```csharp
/// <summary>
/// 当前芯片在各个 Vf 配置点上的电压结果。
/// </summary>
[Grade("Vf电压", Id = VfPoint.SourceId)]
[NotMapped, JsonIgnore]
public List<VfPoint> VfPoints { get; set; } = [];
```

该文件已经引用 `System.ComponentModel.DataAnnotations.Schema` 和 `Newtonsoft.Json`。

| 声明 | 作用 |
| --- | --- |
| 集合的 `Grade.Id = VfPoint.SourceId` | Vf 结果集合的稳定身份 |
| 指标的 `Grade.Id = "voltage"` | 集合内部电压指标的稳定身份 |
| `NotMapped, JsonIgnore` | 通过现有 `MeasurementData` 保存集合 |
| `CsvTemplateField("Vf")` | 声明可导出字段及默认名称 |

不要给 `VfPoints` 添加独立的 `JsonColumn`。现有 `MeasurementPayload` 会发现它，并把结果放入固定的 `MeasurementData` JSON 列。

集合 Id、来源 Id 和指标 Id 是不同层次的身份。这里集合和来源都取 `vf`，指标取 `voltage`；名称不必与 C# 属性名相同，但发布并产生数据后应保持稳定。

## 六、声明 Vf 点来源

在 `StationTestSettings.MeteringCondition` 上用 `[PointSource(VfPoint.SourceId, DataType.Vf)]` 将结果集合 `vf` 关联到计量组。来源目录按 `DataType.Vf` 查找对应的 `ConditionItem`，读取其中的 `ConditionItems`。

## 七、计量点工作台编辑 Vf

`MeteringConditionViewModel` 把当前工位 Vf 类别传给 `VoltageMeteringViewModel`。添加、删除、修改和调整顺序都直接操作该类别的点集合。指定电流点沿用 Ith 选项，指定功率点使用单值条件。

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
MeteringCondition 中 Vf 类别的 ConditionItems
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

两种模式的配置点都在 Vf 类别的 `ConditionItems` 中。分档、合格条件和 CSV 的候选数量来自这个集合。

现有 `PointSourceObserver` 负责监听配置集合增删、点属性变化、配置容器和集合替换。配置点和集合需要继续遵循现有通知约定，编辑时不要重建所有点并重新生成身份。

页面现有的两层启用保持不变：

- 左侧勾选指标：允许在右侧判断行中选择它。
- 右侧勾选判断行：决定该行是否参与实际判断。

新增配置点只增加候选项，不会自动替用户增加判断行。分档与合格条件各自保存启用状态和规则。

## 九、步骤 5：选择按点写入的入口

执行器为每次 Action 调用设置 `CurrentPoint` 时，使用两参数 `RecordPoint`。

```csharp
data.RecordPoint(result => result.OsaPoints, measurement);
```

从一次 LIV 扫描的曲线计算多个结果时，使用三参数 `RecordPoint`，直接传入本次计划中的运行点。两个入口均定义在 [OperationRunData.cs](../BarChip.Flow/Operation/OperationRunData.cs)。

```csharp
data.RecordPoint(result => result.VfPoints, point, measurement);
```

现有 `PointResultWriter` 会：

1. 验证配置点来自本次运行计划。
2. 验证配置点来源与结果集合一致。
3. 复制结果对象，并填写对应的 `PointId`。
4. 使用当前运行点冻结的 `k` 和 `b` 补偿结果副本中的 `Voltage`。
5. 校验数值，拒绝 NaN 和无穷大。可空指标允许使用 `null` 表示缺测。
6. 同点再次写入时替换原结果，保持点身份唯一。

不需要为 Vf 再编写专用写入器。不要通过伪造 `MeasurementPoint` 或临时设置 `CurrentPoint` 来绕过计划校验。

## 十、步骤 6：从业务算法提交 Vf 结果

### 1. 使用运行开始时冻结的配置

读取本次运行的 Vf 点：

```csharp
var points = data.PointPlan.Points(VfPoint.SourceId);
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
| `data.Result.LivResults` | 通过上游 LIV 流程节点的 ID 匹配 `PointId`，再读取 Ith。取值示例见 [运行参数接入说明](../BarChip.Flow/运行参数接入说明.md) |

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

    foreach (var point in data.PointPlan.Points(VfPoint.SourceId))
    {
        // 得到独立配置副本，保留实际条件类型和点身份。
        var condition = point.Configuration<CustomConditionItem>();

        // 由业务算法计算指定条件下的原始电压，写入器应用点位补偿。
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

调用时机是当前 Chip 已开始、需要的 LIV 数据和算法输入已准备好之后、执行结果判断之前。

该方法逐点提交；计算中途抛出异常时，之前成功提交的点可能已经存在。生产执行仍应按现有异常处理停止或报告失败，不能把部分结果当成所有点都已完成。

### 3. 临时验证调用

在已经开始当前 Chip 的 Action 内，可以临时加入以下代码，验证两个配置点的结果写入。`RecordVfResults` 与调用代码放在同一个 Action 类中：

```csharp
var data = context.GetData<OperationRunData>();
var points = data.PointPlan.Points(VfPoint.SourceId);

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

此时 LIV Action 保持原有执行方式，不需要添加 `PointSource = VfPoint.SourceId`。添加该声明会让执行器针对每个 Vf 点重新调用整个 LIV Action。

如果以后新增独立的、每次只处理一个配置点的电压 Action，则可以声明 `PointSource = VfPoint.SourceId`，由执行器逐点调用。在该动作中使用原有两参数 `RecordPoint` 即可；不要再手动循环一遍所有点。

当前 `LivScanAction` 只生成演示曲线，并未完成这里的 Vf 业务算法。提交曲线与提交 `VfPoints` 是两个不同步骤。

## 十一、分档和合格判断如何取值

某个 Vf 点的规则目标为：

```csharp
var target = new GradeMetricTarget(
    MetricId: "voltage",
    CollectionId: VfPoint.SourceId,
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

## 十二、型号复制

复制“计量条件”时，Vf 随 `MeteringCondition` 一起复制。复制“测量点条件”或依赖它的判断规则与 CSV 模板时，点来源目录从计量条件中复制 `DataType.Vf` 的类别并保留 `PointId`。同时选择两项时，同一类别只进入目标工位一次。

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

模板通过 `ResultExportMetadata` 发现带 `CsvTemplateField` 的字段，从该特性取得字段 Id `voltage`、说明“电压”、单位 `V` 和默认导出名称 `Vf`。集合 `vf` 只用于定位测量点，不作为表头前缀；例如第一个点输出 `N_Vf0_条件`。仅有 `Grade` 的属性不成为导出选项；只有 `CsvTemplateField` 的字符串或日期属性也能导出。

之后需要在模板页面选择相应指标和点位并保存模板。指标自动进入目录，不代表已保存模板会自动增加输出列。

生产 CSV 使用任务启动时冻结的型号模板和测点配置。给 Vf 结果增加 CSV 字段时，在属性上标注 `[CsvTemplateField]`，并在测量代码给它赋值。详见 [CSV 文件模板说明](../FileOperation/Csv/DOCUMENT_TEMPLATE.md)。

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

检查 `station.MeteringCondition?.Find(DataType.Vf)?.ConditionItems.Count`，确认计量点工作台的 Vf 类别含有所需的点。

来源为空或点集合为空时，没有点候选是正常现象。默认初始化条件容器不会自动创建测试点。

### 2. 提示结果集合缺少配置来源

检查集合的 `Grade.Id = VfPoint.SourceId` 与 `StationTestSettings.MeteringCondition` 上的 `PointSource(VfPoint.SourceId, DataType.Vf)` 是否一致。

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

检查源型号的 `MeteringCondition.Items` 是否保存了 Vf 类别。它随计量条件整组复制。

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

- 集合身份 `vf` 与指标身份 `voltage` 保持稳定。
- 新增配置来源时，确认配置通知、型号复制及运行计划都使用同一份数据。
- 验证完成后再更新验证记录，不把示例或待实施步骤写成已完成功能。

相关说明：[测量集合声明式机制](测量集合声明式接入方案.md)、[从零接入测量集合](分档扩展与集合来源接入说明.md)、[合格与分档 Action 接入](合格条件与分档Action接入说明.md)。
