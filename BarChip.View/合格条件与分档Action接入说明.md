# ResultItem 合格条件与分档

合格条件页使用当前工位的配置，保存位置为 `StationCondition.Qualification`。与参数分档规格一样，左侧 `EnabledMetricKeys` 只控制可选属性，右侧 `Rules` 单独控制判断行及是否参与判断。左侧停用属性会保留已有行、目标和范围；启用行引用不可用属性时，保存和运行都会报告配置错误。

单值组使用 `ResultItem` 外层的 `[Grade]` 数值属性。集合按 `PointSource` 和配置点 `PointId` 展开，左侧分组默认折叠。展开分组启用指标，再添加规则行。加了同一个数值的 `[CsvTemplateField]` 后，还可在模板中选择对应工位或点的结果。完整步骤见[结果字段接入](../PROJECT_GUIDE.md#10-新增字段与测量点)。

规则列表中每行最前面的复选框均绑定该行的 `IsEnabled`，同时控制编辑状态和是否参与计算。未勾选的行保留属性和范围，跳过该行的属性及范围校验，不进入判定计划，也不产生判定或分档明细；重新勾选后按保留的配置参与判定。左侧属性仍然可选，不会因右侧取消勾选而被停用。

全部行均未勾选时，合格性返回 `NotConfigured`，不覆盖已有 Chip 结论；分档返回空集合。运行前创建的计划会冻结当时的行勾选状态，后续编辑应用于新创建的计划，不改变已经启动的测试。

合格条件的属性表头和判断项表头与参数分档规格统一，背景复用 `SurfaceAltBrush`，文字复用 `TextPrimaryBrush`，随主题切换。后续调整表头颜色时继续使用公共主题资源，强调色用于添加等操作按钮。

参数分档规格页点击档位色块可打开共享调色板。点击吸管时调色板立即隐藏，随后用左键点击屏幕上的颜色即可应用到当前档位，按 Esc 或右键取消取色。使用调色板、预设或颜色值编辑时，点击「确定」才应用。确认、取消沿用 `ClassificationViewModel` 的命令，共享控件的接入及样式见 [BarChip.Share](../BarChip.Share/README.md)。

参数分档规格页不显示底部错误摘要，`ClassificationViewModel` 不再在编辑时汇总整页校验消息。判断项旁的选择提示继续保留，保存和运行创建分档计划时仍由 `ClassificationService.Validate` 校验配置；后续扩展校验规则时集中维护该服务。属性目录加载异常使用 `HomePage` Token 的 Growl 通知。

## 在 Action 中调用扩展方法

扩展方法位于 `BarChip.Common.Models.ResultEvaluationExtensions`，判定只读取传入的 `ResultItem`，不访问硬件或数据库。`BarChip.Flow` 无需引用 WPF 或 `BarChip.View`。

```csharp
using BarChip.Common.Models;
using BarChip.Flow.Operation;
using FlowEngine;

public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
{
    cancellationToken.ThrowIfCancellationRequested();
    var data = context.GetData<OperationRunData>();
    var settings = context.GetStationSettings<IResultEvaluationSettings>();

    // 使用当前工位的配置，两个方法均针对同一个 ResultItem。
    var qualification = data.Result.EvaluateQualification(settings);
    var grades = data.Result.EvaluateGrades(settings);

    // 将明细写入当前 Chip，并按合格结果更新 Passed。
    data.RecordEvaluation(qualification, grades);
    return Task.CompletedTask;
}
```

现有 `builtin.grade`（`GradeChargeAction`）已使用上述实现。把它放在需要判断的测量属性均赋值后；过早执行时缺测会判为无效结果。脚本可使用相同方法，显式写 `using BarChip.Common.Models;`，并把 `context` 换为 `Context`。

```csharp
using BarChip.Common.Models;
var data = Context.GetData<BarChip.Flow.Operation.OperationRunData>();
var settings = Context.GetStationSettings<IResultEvaluationSettings>();
var qualification = data.Result.EvaluateQualification(settings);
var grades = data.Result.EvaluateGrades(settings);
data.RecordEvaluation(qualification, grades);
Context.Log($"合格判定：{qualification.Status}");
```

只想判断而不修改运行记录时，调用扩展方法即可；不要调用 `RecordEvaluation`。扩展方法返回结果，不会修改测量值。

## 一份配置复用多次

批量判定时先创建不可变计划，避免每颗 Chip 都重复解析配置：

```csharp
var qualificationPlan = settings.CreateQualificationPlan();
var gradePlan = settings.CreateGradePlan();

QualificationEvaluationResult qualification = result.EvaluateQualification(qualificationPlan);
IReadOnlyList<GradeMatchResult> grades = result.EvaluateGrades(gradePlan);
```

正常生产流程在开始前冻结这两份计划，每颗 Chip 的全部测量 Action 完成后自动判定并采集快照。因此，即使流程没有添加 `builtin.grade`，已配置的合格条件仍生效；自定义 Action 可用扩展方法提前读取判定明细。分档结果不决定整颗 Chip 的 OK/NG。

如果只判断某一条属性，可直接使用单条规则（例如临时检查，无需界面配置）：

```csharp
var rule = new QualificationRuleDefinition(
    1,
    new GradeMetricTarget("ith"),
    "阈值电流 / mA", 3, 65);
QualificationMatchResult item = rule.Evaluate(result);

var osaRule = new QualificationRuleDefinition(
    2,
    new GradeMetricTarget("wavelength", "osa", configuredPointId),
    "光谱点中心波长 / nm", 970, 980);
var osaItem = osaRule.Evaluate(result);
```

## 结果含义

合格范围采用 **`Min ≤ Value ≤ Max`**，允许 `Min == Max`。启用的每一条判断行都必须满足范围。

| `QualificationStatus` | `Passed` | 含义 |
| --- | --- | --- |
| `Passed` | `true` | 所有启用行满足范围 |
| `Failed` | `false` | 至少一项数值越界 |
| `InvalidResult` | `false` | 缺测、NaN、无穷大、缺少点位、重复点位等 |
| `NotConfigured` | `null` | 没有启用判断行，不生成合格结论 |

`qualification.IsQualified` 仅在 `Passed` 时为 `true`。需要区分未配置、越界和数据无效时读取 `Status`。`Items` 保留每条规则的 `Target`、`DisplayName`、`Value`、`Min`、`Max`、`Status` 和 `Message`。同时存在越界和无效数据时，总状态为 `InvalidResult`，各行明细仍完整保留。

分档继续使用 **`Min ≤ Value < Max`**，要求 `Min < Max`。`EvaluateGrades` 返回每个属性的独立结果：`Matched`、`NG`、`Conflict`、`InvalidResult`。多个档位命中时返回冲突及全部匹配档位，不任取第一个。

## 记录和配置

- `OperationRunData.Qualification` / `Grades` 保存当前判定；`Capture()` 将明细带入 `OperationChipMeasurement`。
- `BeginChip()` 清空测量结果和判定明细。已经采集的记录不随配置修改或下一颗测试改变。
- `RecordEvaluation` 保留已有 NG：之前调用 `SetVerdict(false)` 后，后续合格判断不会把它覆盖为 OK。未配置合格条件时保留原结论。
- 测试记录 CSV 包含 `合格条件结果(JSON)` 和 `分档结果(JSON)`，可追溯每项失败原因及范围。
- 复制“合格条件”或“属性分档”时自动包含“测量点条件”，扫描全部来源并保留关联。旧规则字段没有转换入口。
- 生产执行器完成判定后，等待 `ProductionResultStore` 保存当前工位的 `TestResult`。`Passed` 和 `Rank` 保存合格结论与分档摘要，`MeasurementData` 的 `$qualification` 保存当次逐项合格明细。运行界面保留逐项分档明细和原始曲线。

相关实现：`BarChip.Common/Models/QualificationEvaluation.cs`、`ResultEvaluationExtensions.cs`、`BarChip.View/Services/Evaluation/QualificationService.cs`、`BarChip.Flow/Actions/GradeChargeAction.cs`。

## 合格判断列表

所有判断项直接添加到同一列表，不再先选择单值或集合分组。每行可选择左侧已启用的任意属性，切换属性会清空该行范围；关闭属性保留原规则和范围。规则只保存启用状态、目标及上下限，不再保存 GroupId。

合格条件和参数分档规格的左侧属性目录默认只显示顶层分组。点击集合或配置点标题可逐级展开。两页共用 `GradeNodeViewModel.IsExpanded` 的初始状态，目录刷新时复用节点并保留用户已展开的分组，切换工位时重新以折叠状态加载目录。

合格条件与属性分档的左侧目录共用 `Resources/Templates/Classification.xaml` 中的 `GradePropertyTreeNodeTemplate`。集合、配置点、实际属性逐级缩进 16 像素；属性行保留与父节点相同的箭头占位，使实际属性的文字始终在父节点文字右侧。整行底色也随层级缩进，集合与配置点用主题底色区分，启用属性保留选中底色。分组按钮的基础样式在 `Resources/Styles/Conditions.xaml` 的 `GradePropertyTreeGroupButton` 中维护；新增结果集合沿用 `GradeNodeViewModel.Depth`，无需为页面单独定义树样式。
