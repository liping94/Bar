# 结果分档配置

> 早期界面实现记录。当前指标发现、规则结构及扩展代码见[结果字段接入](../PROJECT_GUIDE.md#10-新增字段与测量点)和[分档与合格条件](../BarChip.View/合格条件与分档Action接入说明.md)。

入口：测试参数 → 选择工位 → 分档。正式页面为 `BarChip.View.Views.ClassificationView`，按现有 Prism MVVM、工位导航及统一保存链实现。

新增集合出现“未注册来源”，请先阅读[分档扩展与集合来源接入说明](分档扩展与集合来源接入说明.md)。目前自动发现属性，配置点来源只接通了 `OsaPoints`；新增 `Livs` 等集合还需接入来源、稳定身份、通知和结果上报。

## 操作

1. 在光谱配置中维护测试点。分档页按该工位 `SpectralCondition.ConditionItems` 的实际点数展开 `OsaPoints`，每个点分别显示中心波长、峰值功率等带 `[Grade]` 的数值属性。
2. 在左侧勾选属性。所有判断项下拉框同步更新；勾选不自动创建判断行。
3. 添加判断项，选择具体属性或具体光谱点的属性，填写十档 Min / Max。每档可以修改名称、颜色，每行可以独立停用。
4. 使用测试参数顶部的“保存全部”。任何工位的启用规则存在失效引用、空范围、非有限值或 Min ≥ Max 时，保存会被阻止；原有文件保持不变。
5. 测试代码上报 `ResultItem` 后，每颗 Chip 完成时自动执行属性分档。测试记录的“属性分档”列显示摘要，悬停查看每项测量值、档位名称、颜色、区间或冲突；CSV 最后一列保留完整分档 JSON。

新配置只创建十个默认档位，不预先勾选属性，不添加示例规则或范围。截图中的数值来自独立测试数据。

## 属性和点位

```csharp
// 新增标量只需要添加数值属性与特性；默认未启用。
[Grade("阈值电流 / mA")]
public double? Ith { get; set; }

// 集合本身是分组，只有数值叶子可进入下拉框。
[Grade("光谱点")]
public OsaPoint[] OsaPoints { get; set; } = [];

public sealed class OsaPoint : IGradePoint
{
    public Guid PointId { get; set; }
    [Grade("中心波长 / nm")]
    public double? CenterWavelength { get; set; }
    [Grade("峰值功率 / dBm")]
    public double? PeakPower { get; set; }
}
```

`GradeMetadata` 缓存类型元数据。支持数值标量、带特性的嵌套对象和一层集合；集合元素必须实现 `IGradePoint`。字符串、枚举、循环引用及集合套集合给出明确诊断。新增另一种集合时，除了在 `ClassificationService.Metrics` 中接入其配置点来源，还需补齐配置持久化及身份校验、ViewModel 来源订阅、结果上报与快照；Common 层不依赖 View 层。完整要求见上述扩展说明。

`ConditionBaseItem.PointId` 在创建配置点时生成，保存后恢复相同身份。旧文件缺失或为空的 ID 会补齐，重复 ID 拒绝加载。`OperationExecutionService.SpectralPoints` 将此 ID 传入执行快照。结果生成代码必须沿用快照中的 PointId：

```csharp
// measuredCenterWavelength / measuredPeakPower 来自实际测量与结果计算。
var pointResult = new OsaPoint
{
    PointId = spectralPoint.PointId,
    CenterWavelength = measuredCenterWavelength,
    PeakPower = measuredPeakPower
};

var target = new GradeMetricTarget(
    nameof(OsaPoint.CenterWavelength), nameof(ResultItem.OsaPoints), spectralPoint.PointId);
if (!GradeMetadata.TryRead(result, target, out var value, out var error))
{
    // 将 error 交给调用方；缺测、重复身份等不能转换成有效的零值。
}
```

规则保存结构化 `Target`（MemberPath / CollectionPath / PointId），不使用展示名或数组下标定位。显示的 `[0]`、`[1]` 是当前索引。重排点位只更新显示顺序，规则和范围仍指向原点；同名新点不能继承旧点规则。

## 状态与保存

| 操作 | 结果 |
| --- | --- |
| 停用已被规则引用的属性 | 从所有下拉候选移除；保留目标与十档范围，显示失效提示，启用规则阻止保存。 |
| 重新启用原属性 | 恢复选择及原范围。 |
| 删除配置点 | 保留引用和范围，提示点位缺失；不会自动引用顶替该下标的新点。 |
| 更换判断项 | 清空该行十档范围，避免不同单位误用旧数值。 |
| 修改点名称、激励值 | 实时刷新节点名称与显示信息，身份与范围保持；激励条件变更后应由操作员复核范围。 |
| 停用判断行 | 保留配置，跳过该行引用及范围校验。 |
| 切换工位 | 切换到对应配置并解除旧工位监听。 |

持久化位置为 `StationCondition.Classification`。`Settings` 直接引用此对象，`ClassificationRuleEditor` / `ClassificationRangeEditor` 仅负责 UI 编辑与验证反馈。候选移除导致 ComboBox 回写 null 时不会清掉持久化目标。非法数字文本保留在当前编辑器中，其数值模型置空，使统一保存无法绕过错误。

配置变更调用 `AppContext.NotifyStationConfigurationChanged`，父页显示未保存标记。校验接入 `AppContext.SaveAsync`，覆盖所有工位，即使当前不在分档页也不能保存无效的启用规则。

## 自动判档规则与调用

每条启用的属性规则独立匹配全部十档，不进行跨属性 AND/OR 合并。每个光谱点的中心波长、峰值功率都是独立属性。区间统一为 `[Min, Max)`：包含 Min，不包含 Max；最后一档的 Max 同样不包含。Min = Max 是空区间，不能保存或启动测试。

| Status | 含义 | 返回内容 |
| --- | --- | --- |
| `Matched` | 唯一命中 | `Grade` 包含 Number、Name、Color；`MatchedIntervals` 保存当时的区间。 |
| `NG` | 有效数值未命中任何档位 | `Grade` 为 null，`Matches` 为空，保留测量值。 |
| `Conflict` | 命中多个档位 | 不选择首档；`Matches` 和 `MatchedIntervals` 保存全部匹配明细。 |
| `InvalidResult` | 缺测、重复点位、属性不存在或非有限数值 | 返回明确 Message，不用零值或其他点位替代。 |

```csharp
// 直接根据当前工位配置计算；返回每条启用规则各自的结果。
IReadOnlyList<GradeMatchResult> outcomes = ClassificationService.Evaluate(station, resultItem);
foreach (var outcome in outcomes)
{
    if (outcome.Status == GradeMatchStatus.Matched)
    {
        var grade = outcome.Grade!;
        // grade.Number / grade.Name / grade.Color
    }
    // NG、Conflict、InvalidResult 根据 outcome.Status 分别处理。
}

// 多次测试时先创建不可变计划，避免运行中读取可变配置。
var plan = ClassificationService.CreatePlan(station);
var firstResult = plan.Evaluate(resultItem);

// 只计算计划中的某一个属性：
var onePropertyResult = plan.Rules[0].Evaluate(resultItem);
```

运行计划和每项结果都会保存档位元数据快照，之后修改名称、颜色、区间不会改变历史结果。停用规则不参与判档；没有启用规则时返回空列表。多个判断行即使选择同一属性，也按各自行号和范围独立返回。

## 测试流程接入

`OperationRunData.Result` 是当前 Chip 的结果对象。`BeginChip` 创建新的 ResultItem，`Capture` 复制数值和 OsaPoints，防止跨 Chip 复用或后续赋值改写历史结果。

```csharp
// Action 或脚本中；变量 measured... 来自实际测量及现有计算逻辑。
var run = Context.GetData<BarChip.Flow.Operation.OperationRunData>();
run.Result.Ith = measuredIth;
run.Result.Iop = measuredIop;

// 在当前光谱点执行期间上报，自动沿用 run.SpectralPoint.PointId。
run.RecordSpectralResult(measuredCenterWavelength, measuredPeakPower);
```

同一点再次上报会替换该点结果，不会追加重复身份。方法拒绝未知点位和非有限数值；某个指标缺测时可传 null。`RecordSpectrum` 继续保存原始曲线，不从曲线擅自推导中心波长算法或测量单位。

`OperationExecutionService` 在运行前校验并冻结分档配置，在每颗 Chip 测试完成后计算 `OperationChipMeasurement.Grades`，同时保留 `Result` 快照。测试记录展示与 CSV 读取这份结果，不重新读取当前配置。

每属性的 NG 是该属性的分档结果。现有 `SetVerdict` / 整颗 Chip 合格判定保持独立，避免把尚未定义的跨属性合并规则引入良率统计。

## 主题与布局

复用项目的 `DynamicResource` 语义画刷，深浅主题即时切换。属性面板、分组、输入框、下拉框、选中和键盘焦点均由背景色区分，不使用装饰边框或网格线。

配置光谱点时，单值组默认折叠，光谱点优先展开；可随时展开单值组。判断项列冻结，宽度不足时仅表格横向滚动，十档输入保持最小宽度。页面业务逻辑位于 ViewModel，code-behind 仅调用 `InitializeComponent`。

![深色 WPF 页面](previews/classification/dark-1920.png)

![浅色 WPF 页面](previews/classification/light-1920.png)

测试记录中的分档明细使用同一套语义主题色；档位色块保留判档时的颜色，冲突同时显示所有匹配区间。

![深色分档明细](previews/classification/grade-details-dark.png)

![浅色分档明细](previews/classification/grade-details-light.png)

## 验证与范围

`BarChip.View.Tests/ClassificationTests.cs` 覆盖元数据、按 ID 读取结果、集合增删重排、引用失效及恢复、工位隔离、旧文件迁移、真实文件保存与错误阻断、实际 WPF 编辑/下拉/颜色操作、Prism 导航和统一保存标记。测试使用临时参数文件，未修改用户 Param。

配置页面阶段：5 组专项及 8 项相关回归通过。自动判档新增 `ClassificationEvaluationTests.cs` 的 4 组测试，合计 9 组分档专项通过，覆盖十档边界、NG、冲突、每点独立匹配、缺测/重复身份、区间/颜色快照、跨 Chip 隔离，以及真实脚本运行、记录展示和 CSV。最后修正浮层边框与浅色冲突提示后，重新运行实际脚本及主题明细测试通过，并验证深浅主题的警告色、档位快照颜色和无装饰边框。

自动判档阶段的相关回归 `OperationModes`、`FlowRuntimeSnapshot`、`OperationControl`、`OperationView` 均通过。独立工位控制测试首次并行启动包含两个脚本冷编译，将该处测试等待上限从 8 秒改为 30 秒并补充超时诊断；暂停、恢复等后续等待仍为 8 秒，生产逻辑未增加等待。

构建通过，仍有依赖兼容性、可空性等已有警告。另修正光谱默认标题的漏字，并将旧测试中的默认行名 `Spectral0` 更新为现有 `DataType.Osa` 对应的 `Osa0`。

```powershell
dotnet build BarChip.View.Tests\BarChip.View.Tests.csproj --no-restore -clp:ErrorsOnly
$env:BAR_CLASSIFICATION_PREVIEW_DIR = 'D:\git\Bar\docs\previews\classification'
dotnet BarChip.View.Tests\bin\Debug\net6.0-windows\BarChip.View.Tests.dll --filter Classification
```

自动判档已按上述规则接入。现有内置光谱采集 Action 仍只取得设备接口，实际设备读取与中心波长/峰值功率计算需由对应 Action 或脚本提供，再按上述接口上报；本次验证使用独立测试脚本，没有向设备发送采集命令。
