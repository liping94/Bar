# CSV 文件模板

`CsvExport` 实现独立的 `ICsvDocumentExport` 接口，用于输出“说明行 + 空行 + 一张数据表”。原有 `ICsvExport`、`CsvProfile` 和追加写入规则不变。

从 **计划配置 → CSV 模板** 打开原生 WPF 工作台。左侧查找字段，中间编辑表头和取值并查看导出预览，右侧配置列属性和输出格式。

计划文件的 `CsvTemplate` 片段保存版本 7 的 `Designer` 和编译后的可执行列。设计定义逐列保存字段身份、表头规则和格式，并保存文件开头与分隔符。旧模板片段随计划读取清除。

## 公共字段与统一数据入口

文件信息、每颗 Chip 的属性、工位条件及结果都来自字段库。文件开头支持固定文本和文件级占位符。取值行可以选用文件信息、Chip 属性、工位条件或工位结果。

字段库统一使用 `[CsvTemplateField]`。`CsvFieldMetadata` 从 `CsvFileInfo` 和 `CsvChipInfo` 读取标注，`CsvPublicFieldCatalog` 将稳定 ID 对应到当前属性路径并解析标题。工位条件从 `StationTestSettings` 共享配置和已注册测点上的标注自动发现。生产导出使用任务启动时捕获的条件值。

真实导出时，业务先在对象初始化处赋值，再通过统一入口冻结一根 Bar：

```csharp
using BarChip.Common.Models.Csv;
using BarChip.Flow.Export;
using FileOperation.Csv;

var file = new CsvFileInfo
{
    BarId = recordedBarNumber,
    Batch = recordedBatch,
    Tester = recordedTester,
    TestStartTime = recordedStartTime,
    ExportTime = DateTimeOffset.Now
};
var data = new CsvReportData(file, chipRecords);
// templates 和 exporter 由构造函数注入，类型为 ICsvTemplateProvider、ICsvDocumentExport。
var template = await templates.LoadAsync(cancellationToken)
    ?? throw new InvalidOperationException("请先保存模板");
await exporter.ExportDocumentAsync(csvPath, template, data.Document, data.Rows, cancellationToken);
```

`chipRecords` 每条为 Common 中的 `CsvChipRecord(CsvChipInfo, IReadOnlyList<CsvStationResult>)`，工位项是 `CsvStationResult(StationId, ResultItem)`。每条记录是一颗 Chip；真实批次、人员和测试时间来自历史记录，不读取当前首页或当前账号。Flow 的 `CsvReportData` 从共同的字段元数据复制属性，并复制各工位 `ResultItem`，不执行业务查询或计算，也不调用语言服务。

`ICsvTemplateProvider` 定义在 Flow，由 View 的 `CsvTemplateStore` 实现，App 将其注册为当前型号存储实例的别名。任务在当前 Bar 的测试和结束处理成功后，直接从原有完成记录组装 `CsvReportData`，放入自己的 `OperationRunData.CsvReport`，并传入 `CsvTemplate`；`CsvExportAction` 注入 `ICsvReportExporter` 后直接写文件。单例服务不缓存任务结果。独立任务只导出自己的工位，模板中其他工位列为空。历史导出也可读取明确路径后调用通用导出器。模板编辑定义和语言资源留在界面层，FileOperation 不反向引用 Common 或 Flow。

完整的字段来源、赋值对应表、可复制调用示例及维护说明见 [模板字段与数据填充](../../BarChip.View/模板字段与数据填充说明.md)。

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
    { "Header": "Ith_条件A", "Value": { "Source": "Test", "TestKey": "11111111-1111-1111-1111-111111111111", "CollectionPath": "Result.LivResults", "ItemKey": "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", "Path": "Ith", "Format": "F3" } },
    { "Header": "Ith_条件B", "Value": { "Source": "Test", "TestKey": "11111111-1111-1111-1111-111111111111", "CollectionPath": "Result.LivResults", "ItemKey": "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb", "Path": "Ith", "Format": "F3" } }
  ]
}
```

上例两列 Ith 的 `ItemKey` 分别是两个 LIV 流程节点的 ID。每行按本颗 Chip 实际保存的节点结果取值。

说明行只能绑定 `Literal` 或 `Document`。数据列还可以绑定 `Common`（本行公共数据）和 `Test`（本行指定工位的结果）。数据列保存最终排列顺序；说明行可以与数据表具有不同的列数。

## 列级表头配置

每个 `CsvTemplateColumn` 同时保存字段身份和显示规则。`FieldKey` 只负责取值，格式和表头属性负责导出表现，因此同一个指标可以在不同工位或不同测量点使用不同的显示方式。

| 属性 | 作用 |
| --- | --- |
| `Header` | 基础列名，例如 `WL0` |
| `IncludeStationPrefix` | 是否加入当前工位配置的前缀，例如 `N` 或 `H` |
| `IncludePointCondition` | 是否加入当前测量点的条件说明，例如 `100mA` |
| `HeaderOrder` | `prefix name condition`、`name condition prefix` 等六种顺序之一 |
| `HeaderJoiner` | 表头片段之间的拼接字符，默认 `_`，也可以留空 |
| `Decimals` | 采用字段默认精度，或指定保留 `0` 至 `12` 位小数 |

例如同一个中心波长字段可生成 `M_WL0_100mA`、`M_100mA_WL0` 或 `100mA_M_WL0`。顺序和拼接字符只改变表头，不改变 `StationId`、`PointId` 或属性路径绑定。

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
- 页面测试对象使用 `CsvStationResult(StationId, Result)`，`Result` 是现有 `ResultItem`。预览中的测试记录、时间和人员都是示例值；真实导出通过 `CsvReportData` 提供当次文件信息和 Chip 结果快照。
- 工位前缀、测点条件和表头片段顺序按列独立设置。模板列使用字段、工位和测点身份取值，同名表头按原列位置输出。
- 型号复制勾选「模板配置」时一并复制依赖的工位与条件，并重映射绑定字段和文件开头占位符中的工位 ID。
- 生产任务启动时使用参与工位的冻结参数生成表头和条件。独立工位任务中其他工位对应的取值留空。

## 结果属性的导出名称

在 `ResultItem` 或现有测量集合的结果属性上添加 `[CsvTemplateField]`，模板通过 `ResultExportMetadata` 自动发现该字段。需要参与合格、分档的数值指标同时添加 `[Grade]`：

```csharp
[Grade("中心波长", Id = "wavelength", Unit = "nm")]
[CsvTemplateField("WL", Id = "wavelength", DisplayName = "中心波长", Unit = "nm")]
public double? CenterWavelength { get; set; }
```

字段库显示中心波长及单位 `nm`。模板保存工位、点位及指标的稳定身份，编译时用当前元数据查找 `CenterWavelength`。保持 `CsvTemplateField.Id` 与测量集合身份时，可以重命名 CLR 属性。

字符串、日期等仅导出字段直接声明即可：

```csharp
[CsvTemplateField("NgCode", DisplayName = "不合格代码")]
public string? NgCode { get; set; }

[CsvTemplateField("FileTime", DisplayName = "文件时间")]
public DateTime? FileTime { get; set; }
```

字段库按所属工位及测点显示字段。未声明 `CsvTemplateField.Id` 时使用 CLR 属性路径作为指标身份。业务先计算需要导出的值，再赋给带 `CsvTemplateField` 的属性或 `CsvChipInfo`。

## 模板校验与实现入口

`BarChip.View/Models/CsvTemplateDefinition.cs` 保存编辑定义并解析字段和表头，`CsvTemplateStore` 按计划读写。字段已从计划或结果模型移除时，工作台会在对应绑定位置提示重新选择。预览和写入使用 `FileOperation.Csv` 的同一解析器。

生产任务用实际经过的 CSV 导出节点登记请求，整根 Bar 成功结束后，由 `BarChip.Flow/Export/CsvReportData` 组装实际 Chip 和工位结果。维护方法见 [模板字段与数据填充](../../BarChip.View/模板字段与数据填充说明.md)。
