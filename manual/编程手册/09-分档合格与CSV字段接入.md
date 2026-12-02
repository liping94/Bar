# 09 分档、合格性与 CSV 字段接入

[返回手册目录](../BarChip开发编程手册.md)

## 一个字段应在哪里声明

| 要出现在什么位置 | 声明位置与特性 | 实际值的来源 |
| --- | --- | --- |
| 合格条件/分档指标树 | `ResultItem` 数值属性，或带集合级 `[Grade]` 的 `ResultPointBase` 数值成员，再标 `[Grade]` | Action 或后处理填写结果；测点从本工位对应的 `[PointSource]` 集合展开 |
| CSV 文件级字段库 | `CsvFileInfo` 公共属性加 `[CsvTemplateField]` | 任务捕获或生成当轮报告时赋值；可用于文件开头和列 |
| CSV Chip 公共字段库 | `CsvChipInfo` 公共属性加 `[CsvTemplateField]` | 每 Chip 组装报告行时赋值；可用于表格列 |
| CSV 工位条件字段库 | `StationTestSettings` 内标量或实际点配置类型的属性加 `[CsvTemplateField]` | 任务启动的工位条件和点快照，可用于文件开头和列 |
| CSV 工位结果字段库 | `ResultItem` 或已注册结果点类型属性加 `[CsvTemplateField]` | 当前轮次对应工位的实测字段，可用于表格列 |
| 生产结果表格自己的固定列 | 生产结果行 VM 的属性以及 `OperationView.xaml` 的列绑定 | `OperationChipMeasurement` 投影到 `OperationResultRowViewModel`。例如状态、时间、分档摘要 |
| 生产结果表格的动态测量列 | 工位结果属性加 `[CsvTemplateField]`，通过 `ResultExportMetadata` 发现 | 从筛选后的实测行收集字段；逐点按已经写入的结果展开 |
| 生产结果明细 | 现成的评价结果对象和行 VM 投影 | 自动评价生成 `GradeMatchResult` 和 `QualificationMatchResult`。生产页分档列展开逐项明细 |

同一个数值需要进规则和报表时可以同时使用两个特性。两个目录各自读取 ID 和展示信息。例如 `VfPoint.Voltage` 同时有 `[Grade]` 和 `[CsvTemplateField]`，而 `ResultItem.Passed` 只标为 CSV，布尔值也不是数值阈值指标。

## 分档和合格候选数据怎样进入列表

1. `GradeMetadata.Describe(typeof(ResultItem))` 扫公共结果类型。标量要是数值，支持可空数值。已声明的复杂结果可以继续向内部扫描。逐点集合通过集合级 `[Grade]` 指向来源，集合元素继承 `ResultPointBase`。
2. `PointSourceCatalogue` 从工位的 `[PointSource]` 解析 `SourceId`，读实际配置出来的测点。`StationMeasurementCatalogue.Metrics(station)` 展开「标量指标」和「测点 × 该集合的各数值成员」，把点名、描述、指标名和单位放进显示项。
3. `ClassificationViewModel` 生成 `VisibleGradeNodes`，`QualificationViewModel` 生成 `VisibleNodes`。页内勾选叶子后把 Key 放进本页设置的 `EnabledMetricKeys`；该项才进入本页规则选择列表 `AvailableMetrics`。规则 UI 用 `SelectedMetric` 绑定选择，配置落到 `Target`。
4. `GradeMetricTarget(MetricId, CollectionId, PointId)` 按 ID 定位。逐点规格键形如 `liv/<PointId>/ith` 和 `vf/<PointId>/voltage`。只有一个启用的 LIV 节点时界面省略点位层级，规则键仍含节点 ID。测点或节点重命名、重排时保留 GUID。若删除重建点，已有规则找不到旧身份，须到配置页重新选定。
5. `QualificationService.CreatePlan`、`ClassificationService.CreatePlan` 校验启用规则、目标是否存在且已勾选、区间和档位定义，生成测试中可复用的计划。生产在启动构建时检查，执行器每颗正常走完工位路线后按当时的计划评价。编辑器试运行跳过这一步自动评价。流程若到达显式「合格条件与分档」节点，它可以在流程中途主动评价，后续节点可读 `run.Qualification` 和 `run.Grades`。

主要入口见 [指标反射](../../BarChip.Common/Models/GradeMetadata.cs)、[工位目录](../../BarChip.View/Services/Evaluation/StationMeasurementCatalogue.cs)、[分档列表](../../BarChip.View/ViewModels/ClassificationViewModel.cs)、[合格列表](../../BarChip.View/ViewModels/QualificationViewModel.cs)、[分档编译](../../BarChip.View/Services/Evaluation/ClassificationService.cs)、[合格编译](../../BarChip.View/Services/Evaluation/QualificationService.cs)、[显式节点](../../BarChip.Flow/Actions/GradeChargeAction.cs)。

### 评价边界、缺测和生产页显示

| 功能 | 结果 |
| --- | --- |
| 合格区间 | `[Min, Max]`，上下限都参与。全部规则合格才返回 true。任一越界或无有效值返回 false。 |
| 合格未配置 | `NotConfigured`，评价结论为 null。若其他业务 Action 通过 `SetVerdict` 给过结论，保留它。 |
| 分档区间 | `[Min, Max)`。有且仅有一个命中是 `Matched`，未命中 `NG`，多段命中 `Conflict`；缺测、NaN 或无穷大是 `InvalidResult`。 |
| 合并业务结论 | `RecordEvaluation` 同时保存两套明细，将有值的合格性并入 `Passed`。`SetVerdict(false)` 的结果会保留，后来通过也不会覆盖。分档结果独立记录，不改变 `Passed`。 |
| 捕获与存储 | `Capture()` 写 `Result.TestTime` 和最终 `Result.Passed`。有分档且 `Result.Rank` 为空时汇总排名文字。`CommitAsync` 写结果快照；逐规则评价由此次运行对象保存供界面显示。 |
| 生产页 | `OperationResultRowViewModel` 将逐项分档变成 `GradeResults` 与 `GradeSummary`。已有分档列可显示相应已评价项。原始测量值按下节的动态列规则显示。 |

参见 [合格算法](../../BarChip.Common/Models/QualificationEvaluation.cs)、[分档算法](../../BarChip.Common/Models/GradeEvaluation.cs)、[Chip 捕获和结果状态](../../BarChip.Flow/Operation/OperationRunData.cs)、[生产结果行](../../BarChip.View/ViewModels/Operation/OperationResultRowViewModel.cs)、[生产页结果表](../../BarChip.View/Views/OperationView.xaml)。

### 为什么生产结果列表也能自动出现新列

1. `OperationResultRowViewModel` 从 `OperationChipMeasurement.Result` 读取 `ResultExportMetadata`。顶层标量只有当前行有值才提供列。逐点集合按实际已写入的每个点展开，点已写入而数值为空时单元格显示「—」。表头取测点名、指标显示名和单位，点名缺失用集合名称与序号。
2. `OperationViewModel.RefreshResults` 筛选工位、Bar、Chip、判定后取最近 200 条，按列 Key 求并集。XAML 上的附加属性 `OperationResultColumns.Items` 接收 `ResultColumns`，生成只读 DataGrid 列，绑定结果行的索引器。其他行缺少该列的数据仍显示「—」。
3. 新增测量字段复用工位结果的 CSV 特性和实际写入路径。只有 `[Grade]` 的成员进入规则目录，添加 `[CsvTemplateField]` 后参与实测列。若需求是增加一个总会显示的固定身份列，则在对应行 VM 增加值并更新 XAML 的固定列。
4. 生产页「导出」走 `OperationViewModel.CreateCsv`，从全部当前筛选结果生成固定身份列、评价明细和动态测量列。按 Bar 的流程报告走已保存模板，有自己的表头、格式、参加工位和文件开头。调试时先根据使用的导出入口选断点。

见 [行数据和动态列身份](../../BarChip.View/ViewModels/Operation/OperationResultRowViewModel.cs)、[筛选、列和生产列表导出](../../BarChip.View/ViewModels/OperationViewModel.cs)、[DataGrid 附加属性](../../BarChip.View/Uc/OperationResultColumns.cs)。

### 在 Action 外读取候选和复算

以下方法体用于 `BarChip.View` 的诊断服务。`station` 是按 GUID 取得的当前 `StationCondition`，`result` 可以是当前调试结果，或者由 `ProductionResultStore.ResultsAsync(testRunId, token)` 查询得到。用当前规则复算旧测量会得到当前版本结论。要核对历史实测结果当时的结论读已存的 `Passed` 和 `Rank`，再根据轮次的配置快照确认当时规则。

```csharp
var metrics = QualificationService.Metrics(station);
var enabledMetrics = metrics.Where(metric =>
    station.Qualification.EnabledMetricKeys.Contains(metric.Key)).ToArray();
var qualification = QualificationService.Evaluate(station, result);
var gradeResults = ClassificationService.Evaluate(station, result);
```

## CSV 字段库、模板、取值之间的关系

1. 启动模板设计器后，`CsvFieldMetadata` 扫 `CsvFileInfo` 和 `CsvChipInfo`。`CsvPublicFieldCatalog` 将属性说明映射成公共来源。`CsvTemplateConditionMetadata.StationFields` 读共享工位根的可用标量，`PointFields(point.GetType())` 从实际点类型取得各点可用的值和单位。
2. `CsvTemplateCatalog.DescribeStation` 将点目录与条件值放进工位快照。随后 `CsvTemplateDefinition.GetFields()` 把文件字段、Chip 字段、工位条件和 `ResultExportMetadata` 发现的可导出结果组装成设计器字段。结果字段按工位复制，逐点结果再按 `SourceId / PointId` 展开。空的条件属性可显示，父对象缺失则目录中没有该字段。
3. `CsvTemplateDesignerViewModel` 刷新目录并按工位参加状态、类别、测点和搜索词筛选。左侧字段列表绑定 `CatalogGroups`，选列来源绑定 `BindingFields`，前奏字段绑定 `PreambleFields`。把字段添加或拖到列后，`Columns` 持有列序、`FieldKey`、表头组合及精度。只要字段身份稳定，就可重新解析属性路径。模板字段只在使用者选入布局后生成对应的 CSV 列。默认模板由独立的选列规则构造，新增候选项后若希望默认模板直接带列，改默认选列逻辑或把对应列保存到计划中。
4. 在开始正式生产时，从已保存的模板恢复编辑定义，用本次任务的工位设置和参加集合重新 `CaptureSources`，再 `Compile()`。条件字段转成启动时固定的 literal 文本。文件和 Chip 公共字段绑定到各自快照，结果列绑定工位 ID 和结果路径。非本次任务参加的工位保持已有列的身份和表头，相应值留空。
5. 路线实际到达 CSV 节点且 Bar 完整完成后，`CsvExportAction.ExportRoundAsync` 按 `run.Id` 读已提交的结果，按 `(ChipNumber, StationId)` 查值，每颗 Chip 拼为一行。`CsvReportData` 捕获文件、Chip 与工位结果。`ResolveDocumentValue` 用 `TestKey` 选工位，逐点列再用 `CollectionPath / ItemKey` 选结果对象，最后用 `Path` 取属性。不参加、缺点或数值为空时对应单元格留空。若轮次预计产生的某工位结果记录整条缺失，组装报告会抛错。
6. 设计器的示例轮次和生产数据分开。验证候选、表头和绑定时用模拟预览。要验证实际值，分别检查字段组装处的赋值、结果提交、模板编译和最后导出。应用的生产列表导出与流程里的 Bar CSV 模板导出是各自的入口。

源代码见 [字段属性](../../BarChip.Common/Models/CsvTemplateFieldAttribute.cs)、[公共字段](../../BarChip.Common/Models/Csv/CsvFieldMetadata.cs)、[条件字段](../../BarChip.Common/Models/CsvTemplateConditionMetadata.cs)、[结果字段](../../BarChip.Common/Models/ResultExportMetadata.cs)、[设计器目录](../../BarChip.View/Services/Csv/CsvTemplateCatalog.cs)、[模板定义和编译](../../BarChip.View/Models/CsvTemplateDefinition.cs)、[设计器 XAML](../../BarChip.View/Views/CsvTemplateDesignerView.xaml)、[CSV 取值](../../FileOperation/Csv/CsvExport.Document.cs)。

## 代码教程 按四类接新 CSV 字段

下面示例按类与方法给出替换或插入片段。ID 要在所属目录内唯一，以字母开头，可使用字母、数字、点、下划线、连字符。显示名与默认表头可以改为语言资源键。使用中英文资源时，同步更新 `zh-CN.xaml`、`en-US.xaml`。

### 1 文件公共字段 新增轮次编号

在 `CsvFileInfo` 中新增属性。它属于每份 CSV 一次的轮次资料，所以在组装当前 Bar 的 `reportFile` 时填充。

```csharp
[CsvTemplateField("TestRunId", Id = "TestRunId", DisplayName = "轮次编号")]
public Guid? TestRunId { get; init; }
```

在 `CsvExportAction.ExportRoundAsync` 的 `fileInfo with { … }` 中加入 `TestRunId = run.Id,`。为了让模板模拟示例可校验此列，在 `CsvTemplateCatalog.SampleFile` 加入 `TestRunId = Guid.Parse("c364f5ea-8d2a-453a-9a73-91579ea29719"),`。进入模板设计器，从文件字段库把轮次编号加到前奏或表格。若字段是整个任务共有、且多个 Bar 使用同一个值，赋值入口通常是 `OperationViewModel.CaptureCsvFileInfo`。

### 2 Chip 公共字段 新增芯片身份

在 `CsvChipInfo` 声明以下属性，再在 `CsvExportAction.ExportRoundAsync` 的 `new CsvChipInfo { … }` 中加入 `ChipIdentity = chip.ChipId`；这里的 `chip` 是当前轮次计划中对应的一颗。

```csharp
[CsvTemplateField("ChipId", Id = "ChipIdentity", DisplayName = "芯片身份")]
public string? ChipIdentity { get; init; }
```

在 `CsvTemplateCatalog.CreateSampleRecords` 的公共行对象加入 `ChipIdentity = $"Sample-{chip:D2}"`。保存模板后按一颗 Chip 一行核对，多个工位仍使用同一个公共 Chip 身份。

### 3 工位条件 将已保存配置暴露给 CSV

在 `StationTestSettings` 或其配置子对象里给现有公开标量标注特性。下列是 `TemperatureCondition` 已使用的模式，目标温度已接入，可用它验证页面与报告链，新增条件时在需要的位置采用同样声明。

```csharp
[CsvTemplateField("UiTargetTemperature", Id = "TargetTemperature", Unit = "°C")]
public double? TargetTemperature { get; set => SetProperty(ref field, value); } = 25;
```

若新增实际工位参数，在对应条件 ViewModel 中增加绑定和校验，并保存到测试计划；条件的名称、类型和属性路径由 `CsvTemplateConditionMetadata` 自动发现。若是逐点条件，把特性放到当前使用的点配置派生类的属性，并确认点集合可由 `[PointSource]` 找到。以固定电流点为例，左侧目录的测点标题来自点的名称和 `Describe()/DescribeCsvField(...)`，具体可选属性来自点类型上的特性。修改点名不会改变 GUID。任务启动后再改配置，已编译的该轮 CSV 条件仍取启动时设置。

### 4 工位实测字段 让同一个结果同时参与规则和报告

先在已注册的 `OsaPoint` 内新增一个可空数值。`ResultItem.OsaPoints` 现有集合已经有集合级 `[Grade]`，所以不需要新增公共扫描代码。

```csharp
[Grade("谱宽", Id = "spectral-width", Unit = "nm")]
[CsvTemplateField("SpectralWidth", Id = "spectral-width", DisplayName = "谱宽", Unit = "nm")]
public double? SpectralWidthNm { get; set; }
```

在采集算法取得 `centerWavelengthNm`、`peakPowerDbm`、`smsrDb`、`spectralWidthNm` 后，同一次逐点写入完整结果。此方法体放到光谱采集 Action 中，Action 声明 `PointSource = OsaPoint.SourceId`；执行器提供当前测点，按扫描顺序和点选择运行。确实没有计算出结果时保留 null。

```csharp
var run = context.GetData<OperationRunData>();
run.RecordPoint(result => result.OsaPoints, new OsaPoint
{
    CenterWavelength = centerWavelengthNm,
    PeakPower = peakPowerDbm,
    SmSr = smsrDb,
    SpectralWidthNm = spectralWidthNm
});
```

1. 给该工位添加两个命名不同的光谱测点。在合格、分档页分别勾选目标点的谱宽，然后新增规则。在 CSV 模板添加两列谱宽，表头配上点名或条件，核对各列对应的工位。
2. 临时模拟或用现场驱动给两个点写不同值。规则边界测试可用下限、上限、相邻档交界和缺测，确保同一实测通过正确的标量单位和点身份被读取。模板设计器的示例值由 `CsvTemplateCatalog.SampleResult` 按结果元数据生成，可以先检查两个谱宽字段的表头和绑定。
3. 让工位执行到谱宽采集和提交，回首页按本轮工位、Bar、Chip 筛选。只要结果行进入当前显示范围，两个点各自出现一列「测点名 · 谱宽 / nm」，并显示各自的值。对照该行的分档明细、生产列表导出和 Bar 模板 CSV，检查它们使用的是同一工位、同一测点的值。生产动态列通过元数据生成，无需在 XAML 再声明谱宽列。
4. 生产提交后按轮次读回 `OsaPoints`，检查 `PointId` 和谱宽。此字段随已有集合进入 `MeasurementData` JSON，沿用已有数据库列。把只需导出的已有标量拿出来时，可直接给它追加 `[CsvTemplateField]`，例如 `ResultItem.TestTime`。新增需要数据库保存的顶层属性涉及表结构。初版开发数据库使用匹配新结构的空测试库验证。见 [数据库初始化](../../BarChip.Data/DatabaseSession.cs)。
5. 要新建一整套不依附于光谱或 Vf 的测试集合，按 [稳定时间逐点接入教程](05-结果图表分档与报告.md#新增一套独立测量集合) 新增点配置、`[PointSource]`、结果集合、`[Grade]`、CSV 特性和采集赋值。已有波长差的条件提供 CSV 条件候选，结果根的 `WavelengthDifferences` 集合级 `[Grade]` 当前被注释。仅给集合元素标特性还不会生成逐点结果候选；需要同时接上集合身份和结果持久化。

## 字段出现但取值异常时的断点

| 症状 | 首选检查 |
| --- | --- |
| 合格或分档树都没有指标 | `GradeMetadata.Describe` 是否发现数值，集合有无 `[Grade]`，工位有无匹配的 `[PointSource]` 及实际已配置的点。 |
| 树看得到，规则下拉没有 | 当前页的 `EnabledMetricKeys` 和工位 GUID，规则是否仍绑定已删除的点。 |
| 规则运行后值缺失 | 采集动作是否到达、是否填了 `Result` 或 `RecordPoint`、点 GUID 是否相同、显式评价节点是否早于采集。 |
| CSV 字段库看不到 | 按四类所属目录找对应特性并清空搜索过滤，检查参加工位/测点和公共、前奏、数据列的可用范围。 |
| CSV 里没有新增列 | 设计器是否把字段真正加入布局，模板是否保存到生产使用的测试计划，启动时拿到的是否是这份模板。 |
| 预览有值而生产空白 | 预览示例和生产对象分别赋值。检查 `CaptureCsvFileInfo`、`CsvExportAction` 或实际采集，然后查 `ResolveDocumentValue` 的工位 ID、点 GUID 和路径。 |
| 模板能选但生产结果表没有动态列 | 检查筛选后的测量行有无值或对应的点记录。动态列以当前显示的实测行为准。 |
| 已执行动作但没有生成文件 | 验证路线到达原生导出节点、轮次完成、模板编译、服务器或本地路径和任务日志。单独调试设计器预览可定位格式问题。 |
