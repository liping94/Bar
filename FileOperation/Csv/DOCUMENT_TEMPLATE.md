# CSV 文件模板

`CsvExport` 实现独立的 `ICsvDocumentExport` 接口，用于输出“说明行 + 空行 + 一张数据表”。原有 `ICsvExport`、`CsvProfile` 和追加写入规则不变。

应用入口：**测试参数 → 公共参数 → 模板配置**；曲线坐标已移至工位参数页。旧“CSV 导出”配置页面及其导航、权限、型号复制入口已移除；磁盘上的旧配置文件不会被删除。

桌面页签使用原生 WPF 控件还原已确认原型的布局与交互：左侧选择公共信息、工位和共用指标，右侧预览完整文件并直接修改表头。工位横向分组，可整体移动，并在抽屉中单独调整指标或测量点。页面不承载网页，以分组规则为编辑模型，不再使用旧页面的逐列绑定表单。测试结果预览明确标注为三颗 Chip 示例，不读取生产页测试记录。

每个型号保存一份 `CsvDocumentTemplate.json`。`Designer` 保存共用指标、工位例外、点位选择、顺序、公共字段关联及表头覆盖；`Columns` 是这些规则生成的最终输出列。预览和文件导出都由同一个原生解析器处理。JSON 由程序自动生成，不要求操作员编辑。导入时重新按分组定义生成列，仅接受测量集合方案的版本 3 定义。

## 公共对象如何接入

程序启动或相关模块初始化时登记一个允许导出的对象即可。以下 `GlobalInfo` 是接入示意，不是仓库内预置类：

```csharp
AppContext.Instance.CsvSources.Register("Global", "全局系统信息", () => GlobalInfo.Instance);
```

页面自动列出该类型的可读公开属性，支持嵌套属性、空值、数字、布尔和日期；集合、索引器不作为普通字段。用 `[Browsable(false)]` 排除不应导出的属性。只登记明确允许导出的对象，不扫描全局静态对象或容器服务。增加该对象的公开属性后，刷新来源即可选择，不需要再手配 JSON 或新增逐字段 getter。

页面已经接入 `CurrentHome`（首页产品、批次、晶圆的当前输入）、`System`（当前型号及软件版本）。`document` 和 `chip` 分别代表调用方的文件记录与当前 Chip。历史人员、时间由调用方提供，不能用当前登录人冒充。来源失效时保留关联并阻止导出，需在“管理字段”中重新选择。

真实数据输出时，冻结一次当前公共对象，并明确提供该 Bar 的历史信息：

```csharp
var documentData = AppContext.Instance.CsvSources.CaptureDocument(new CsvFileInfo
{
    BarId = barId,
    Tester = recordedTester,
    TestStartTime = recordedStartTime
});
var rows = AppContext.Instance.CsvSources.CaptureRows(chipRecords);
await new CsvExport().ExportDocumentAsync(csvPath, template, documentData, rows);
```

`Global.DeviceNumber` 表示登记对象的属性关联；模板不会保存它的当前值。`CaptureDocument` 返回独立的值快照，使同一文件不会在逐行输出时混入变化后的全局值。

## 模板示例

以下模板中，工位使用稳定身份；`TestKeyPath` 指明从测试对象的哪个属性读取身份。示例 GUID 需要换成实际工位 ID。

```json
{
  "Version": 1,
  "SplitChar": ",",
  "TestKeyPath": "StationId",
  "PreambleRows": [
    [
      { "Source": "Literal", "Text": "测试开始时间" },
      { "Source": "Document", "Path": "TestStartTime", "Format": "yyyy-MM-dd HH:mm:ss" }
    ],
    [
      { "Source": "Literal", "Text": "测试人员" },
      { "Source": "Document", "Path": "Tester" }
    ],
    []
  ],
  "Columns": [
    { "Header": "Bar编号", "Value": { "Source": "Document", "Path": "BarId" } },
    { "Header": "Chip编号", "Value": { "Source": "Common", "Path": "ChipNumber" } },
    { "Header": "H_Ith", "Value": { "Source": "Test", "TestKey": "11111111-1111-1111-1111-111111111111", "Path": "Result.Ith", "Format": "F3" } },
    { "Header": "N_Ith", "Value": { "Source": "Test", "TestKey": "22222222-2222-2222-2222-222222222222", "Path": "Result.Ith", "Format": "F3" } }
  ]
}
```

说明行只能绑定 `Literal` 或 `Document`。数据列还可以绑定 `Common`（本行公共数据）和 `Test`（本行指定工位的结果）。数据列保存最终排列顺序；说明行可以与数据表具有不同的列数。

`Path` 使用公开属性的点分路径，也支持公共来源快照的 `IReadOnlyDictionary<string, object?>` 键。日期和数值格式使用 .NET 格式字符串及固定区域格式，例如 `F3`、`yyyy-MM-dd HH:mm:ss`、`O`。空格式使用原始值的固定区域字符串表示。

## 真实数据调用

每次调用输出一根 Bar；每条 `CsvAggregateRecord` 代表一颗 Chip。数据可使用现有对象或匿名包装对象，不需要把工位前缀组装成字典。

```csharp
var template = CsvDocumentJson.Deserialize(await File.ReadAllTextAsync(templatePath));
var h = Guid.Parse("11111111-1111-1111-1111-111111111111");
var n = Guid.Parse("22222222-2222-2222-2222-222222222222");
var documentData = new
{
    BarId = "BAR001",
    Tester = "张三", // 从测试时捕获的记录提供，而非当前登录人。
    TestStartTime = new DateTime(2026, 10, 26, 9, 0, 0)
};
var records = new[]
{
    new CsvAggregateRecord(new { ChipNumber = 1 }, new object[]
    {
        new { StationId = n, Result = new { Ith = 12.48 } },
        new { StationId = h, Result = new { Ith = 12.35 } }
    }),
    new CsvAggregateRecord(new { ChipNumber = 2 }, new object[]
    {
        new { StationId = h, Result = new { Ith = 12.41 } }
    })
};
ICsvDocumentExport exporter = new CsvExport();
var preview = exporter.PreviewDocument(template, documentData, records);
await exporter.ExportDocumentAsync(csvPath, template, documentData, records, cancellationToken);
```

输出如下。第二颗 Chip 的 N 工位未测，保留 N 列并留空。

```csv
测试开始时间,2026-10-26 09:00:00
测试人员,张三

Bar编号,Chip编号,H_Ith,N_Ith
BAR001,1,12.350,12.480
BAR001,2,12.410,
```

## 光谱集合中的点位

对工位对象中的 `Result.OsaPoints`，通过 `PointId` 匹配后读取属性：

```json
{
  "Header": "H_PeakPower0_100mA",
  "Value": {
    "Source": "Test",
    "TestKey": "11111111-1111-1111-1111-111111111111",
    "CollectionPath": "Result.OsaPoints",
    "ItemKeyPath": "PointId",
    "ItemKey": "33333333-3333-3333-3333-333333333333",
    "Path": "PeakPower",
    "Format": "F2"
  }
}
```

结果乱序、点位重排不会影响取值。缺失工位、点位或空属性值输出空单元格；错误属性路径、重复工位身份、空白或重复点位身份会报错。GUID 身份按规范格式比较，其他身份按精确字符串比较。

## 预览、写入及型号复制

- `CsvDocumentPreview.Rows` 是只读的逻辑单元格行；`HeaderRowIndex` 从 0 开始。单元格内的换行不增加逻辑行序号。`CsvText` 与实际写入内容相同。
- 空数据仍输出说明行和表头。重复表头按位置保留，取值不会通过表头查找。
- 使用 UTF-8 BOM、CRLF 和 CSV 引号转义。新接口不做追加写入；同目录临时文件写完后才替换目标，失败或取消保留原文件。
- 调用方负责同一 Bar 的分组、Chip 排序、复测取值，以及测试时间／人员的快照。每个 Chip 的同一工位只传入一次。
- 页面测试对象约定为 `{ StationId, Result }`，`Result` 是现有 `ResultItem`。测试记录、时间和人员是示例值；明确选择首页或系统当前来源的字段读取程序当前值。
- 共享指标在每个工位的对应来源测量点上展开；工位例外、手工点选择、删列和改名独立保存。条件变化后先提示同步，不能用旧条件表头输出新测试值。
- “数组起始索引”输入框接受非负整数，默认 `0`，并随模板保存。每个工位的数组指标都从该值开始编号，紧跟导出名：填 `0` 时为 `H_WL0_0mA`、`H_WL1_0mA`，填 `1` 时为 `H_WL1_0mA`、`H_WL2_0mA`；单值指标仍是 `H_Ith`。筛选点位、移动列和结果数组乱序不会重新编号，配置点位重排则需同步模板。起始索引只改变自动表头，数据绑定和手工表头不受影响。
- “表头带测试条件”控制完整条件（含单位），例如 `H_WL0_ITH+100mA`；关闭后为 `H_WL0`。不再单独设置条件单位，导入旧模板时忽略旧 `conditionUnits` 字段。
- “使用工位前缀”默认勾选，关闭后 `H_WL0_ITH+100mA` 变为 `WL0_ITH+100mA`；也适用于工位放在末尾的命名方式。重复表头保留全部工位列，手工修改的表头不受命名开关影响。实际绑定始终使用 StationId 和 PointId。
- 型号复制单独勾选“模板配置”后，自动携带所依赖的工位结构和全部测量点来源，并重映射分组规则与最终列的工位 ID。导入其他型号模板不会按名称猜测匹配。
- 当前不包含公式、多数据表、汇总、自动写入或真实生产数据选择。分组定义仅支持版本 3；旧版本和没有分组定义的逐列模板需重新配置。

## 每行数据列与输出位置

在左侧“数据列”下点击“新增数据列”，选择“固定内容”或已接入对象的属性，填写表头并设置“放到第几列”（从 1 开始）。固定内容每行重复，内容留空时输出空白单元格；文件属性每行使用本文件值，Chip 属性读取当前行的 Chip。

所有数据列都可在列设置中直接指定位置或左右移动，可以插在工位内部、两个工位之间、第一列或最后一列。分组标题只表示连续的同来源列，插入后会自动拆分并对齐。排序使用字段、工位和点位的稳定身份，不用表头识别列；修改表头、移动列不改变取值绑定。

内容及顺序随模板保存，支持撤销、导入导出、型号复制。取消勾选再恢复会保留原位置；新增指标靠近其默认相邻列，保留已有列之间的顺序。旧模板未保存全局顺序时继续按原分组排列。

### 根据每颗 Chip 的测试结果推断字段

逐行来源通过 `RegisterRow<T>` 接入。回调接收该 Chip 的 `CsvAggregateRecord`，可读取 `CommonData` 和各工位 `TestResults`，返回带属性的结果对象。模板选择该对象中的属性，不存储判断代码或当次计算值。判断规则由业务模块实现，可以直接复用已有的合格判定、分档等服务，不在模板页编写公式。

例如已内置“Chip 测试汇总 → 工位结果数”：

```csharp
CsvSources.RegisterRow("ChipSummary", "Chip 测试汇总",
    row => new CsvChipResultSummary(row.TestResults.Count(result => result is not null)));
```

其他推断结果采用同样方式接入：`RegisterRow("Analysis", "Chip 判断", row => analysis.Evaluate(row.CommonData, row.TestResults))`，其中 `analysis` 为业务模块提供的服务，返回类型属性使用 `[DisplayName("判断结果")]` 设置中文选项名。

真实导出前调用 `CaptureRows(chipRecords)`，每颗 Chip 计算一次并冻结结果；将返回的记录传给预览和导出，可保证二者一致。调用方仍需提供已冻结的真实测试结果，以及所用规则需要的历史配置。模板绑定到 `Common` 来源下的 `Analysis.属性名`，仅能放在数据行；它与文件公共信息、固定内容都能设置任意列位置。来源缺失或计算失败会报错，不猜测或伪造推断结果。

## 结果属性的导出名称

在 `ResultItem` 或其已声明测量集合的结果属性上设置稳定指标身份，模板与分档共用 `GradeMetadata` 自动发现指标：

```csharp
[Grade("中心波长", Id = "wavelength", Unit = "nm")]
[ExportName("WL")]
public double? CenterWavelength { get; set; }
```

选择列表显示集合名称及“中心波长（WL）”，单位为 `nm`。`ExportName` 可选，未声明时以指标 ID 作为导出名。版本 3 的定义保存 `osa/wavelength` 等稳定指标身份，生成输出列时才解析为 `CenterWavelength` 属性路径。保持 `Grade.Id` 和来源身份不变时，CLR 属性改名无需修改模板；已有手工表头继续保留。正式读取通过 `CsvTemplateStore.LoadAsync()` 按当前元数据重建绑定；直接读取已保存 `Columns` 的外部调用仍使用原文件中的表头及路径。


## 结果模型变化与模板校验边界

`CsvTemplateDefinition.Parse` / `Validate` 只校验模板结构：版本、格式、字段名称语法、重复选择，以及模板内部的工位和点位引用。它们不要求指标仍存在于当前 `ResultItem` / `OsaPoint` 中，也不会自动移除任何字段。型号启动读取已保存的最终列和工位依赖，不解析 `Designer` 的指标；模型增删或改名属性不会因此阻断主页。损坏的 JSON 或非法模板结构仍需修复。

字段可用性在模板预览、保存和导出时单独检查。`GetUnavailableMetrics` 根据当前 `GradeMetadata` 清单查找不存在的指标以及标量/点位来源发生变化的列，不维护旧字段名单。模板页保留失效字段、列顺序和表头覆盖，并明确列出失效名称；编辑区暂时只显示可用列，保存和导出被禁用，避免静默丢列。打开页面本身不会产生未保存修改。

操作员点击“移除失效字段”后，才从草稿移除相应共用指标、工位例外和列配置，可撤销/重做，也可从当前指标列表重新选择替代字段。保存通过同目录临时文件原子替换，同时在原文件旁生成 `.backup-时间戳-唯一标识` 备份；备份失败时不覆盖原文件。同步测试条件只处理工位/点位引用，不顺便清理失效字段。型号复制只重映射工位身份，保留当前格式中暂时失效的最终列及分组定义，不重新编译或裁剪指标。

维护时，新增指标声明 `[Grade]` 的稳定身份，可选 `[ExportName]`；删除或改名属性不需要修改模板校验代码。直接使用已保存 `Columns` 导出时，通用解析器按实际记录的属性路径读取，路径不存在会报告具体列并保留目标文件。删除指标或改变稳定身份的业务含义无法自动推断，应在模板页重新选择。验证时使用任意未知指标而非固定历史名称，覆盖主页启动、模板保留、显式清理/撤销、保存及复制型号。

### 格式边界

仅接受版本 3 的编辑定义；旧字段和旧版本不自动升级。原型版本 2 模板需要重新配置。业务层的低级 CSV 绑定仍可表达通用属性路径；测量模板以稳定 Id 保存选择，并在正式读取时重新编译路径。

编辑页遇到旧格式或缺少编辑定义的保存文件时，直接按当前工位配置建立版本 3 草稿，不转换旧字段、不显示版本兼容提示，也不提供额外的新建恢复按钮。保存前不修改原文件，选好指标和表头后正常保存即可。已保存的版本 3 定义继续保留；文件损坏或读写失败仍显示实际错误。型号切换不被旧模板格式阻断，正式导出只使用已保存的版本 3 定义。

## 实现入口与当前生产接入边界

分组编辑定义在 BarChip.View/Models/CsvTemplateDefinition.cs，Compile 展开最终列，CsvTemplateStore 按型号保存。公共文件来源用 Register，按 Chip 计算的来源用 RegisterRow，CaptureDocument / CaptureRows 在导出时捕获快照；当前还登记了 ChipSummary 供逐行汇总选用。

模板页预览和导出示例使用统一文档解析器。生产页当前的结果列表导出仍调用 OperationViewModel.CreateCsv，不会自动套用当前型号模板；正式业务需按 Bar 提供真实历史元数据与 Chip 行后调用 ExportDocumentAsync。原理及稳定身份设计见 [综合技术说明](../../PROJECT_GUIDE.md)。

默认集合列名包含集合标识（中文命名模式使用集合名称），避免不同集合复用相同指标短名时混淆。编号在各配置来源内部计算；取值仍按 PointId。
