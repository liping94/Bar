# CSV 文件模板

`CsvExport` 实现独立的 `ICsvDocumentExport` 接口，用于输出“说明行 + 空行 + 一张数据表”。原有 `ICsvExport`、`CsvProfile` 和追加写入规则不变。

应用入口：**测试参数 → 公共参数 → 模板配置**；曲线坐标已移至工位参数页。旧“CSV 导出”配置页面及其导航、权限、型号复制入口已移除。

桌面页签使用原生 WPF 工作区：左侧以“公共信息 / 工位与指标”切换，字段和指标独立滚动并支持搜索。右侧预览完整文件，文件信息行的抓手、名称、值、编辑和移除保持同行，表头点击后打开简短改名窗口。工位横向分组，拖动强调底色的标题可整组排序；左侧统一选择一份指标，按各工位全部配置点生成输出，不提供逐工位设置。统一格式从预览右上角图标展开，默认收起。顶部操作直接展示，次要操作使用带提示的图标按钮。页面不承载网页，以分组规则为编辑模型。测试结果预览明确标注为三颗 Chip 示例，不读取生产页测试记录。

每个型号保存一份 `CsvDocumentTemplate.json`。`Designer` 保存共用指标、选中工位和配置点快照、顺序、公共字段关联及表头覆盖；`Columns` 是这些规则生成的最终输出列。预览和文件导出都由同一个原生解析器处理。JSON 由程序自动生成，不要求操作员编辑。导入时重新按分组定义生成列，仅接受版本 5 定义，不保留逐工位指标、点位筛选或排除列的旧规则。

## 公共字段与统一数据入口

公共信息页面直接列出字段，为每行设置“文件开头 / 数据列”，支持字段名称、固定内容和顺序调整。新增字段窗口按文件 / Chip / 系统分类选择固定模型中的字段，不再提供对象来源和属性路径编辑。

公共属性由 `BarChip.Common/Models/Csv/CsvFileInfo.cs`、`CsvChipInfo.cs` 上的 `CsvField` 标注产生，Common 的 `CsvFieldMetadata` 统一发现，View 的 `CsvPublicFieldCatalog` 只补充标题及绑定。`basic` 决定是否默认显示，中文名来自资源键；系统字段也由 `CsvFileInfo` 明确提供。不再维护 `StandardFields`，不再登记全局对象或逐行回调。Common 不引用 FileOperation、Flow 或 View；Flow 直接引用 Common 与 FileOperation，供 Action 使用，依赖不会回到 View。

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
- 页面测试对象使用 `CsvStationResult(StationId, Result)`，`Result` 是现有 `ResultItem`。预览中的测试记录、时间和人员都是示例值；真实导出通过 `CsvReportData` 提供当次文件信息和 Chip 结果快照。
- 共享指标在每个选中工位的对应来源全部测量点上展开；排序和手工表头独立保存。条件变化后先提示同步，不能用旧条件表头输出新测试值。
- “测量点起始索引”输入框接受非负整数，默认 `0`，并随模板保存。每个工位的数组指标都从该值开始编号，紧跟导出名：填 `0` 时为 `H_WL0_0mA`、`H_WL1_0mA`，填 `1` 时为 `H_WL1_0mA`、`H_WL2_0mA`；单值指标仍是 `H_Ith`。移动列和结果数组乱序不会重新编号，配置点位重排则需同步模板。起始索引只改变自动表头，数据绑定和手工表头不受影响。
- “表头带测试条件”控制完整条件（含单位），例如 `H_WL0_ITH+100mA`；关闭后为 `H_WL0`，不再单独设置条件单位。
- “使用工位前缀”默认勾选，关闭后 `H_WL0_ITH+100mA` 变为 `WL0_ITH+100mA`；也适用于工位放在末尾的命名方式。重复表头保留全部工位列，手工修改的表头不受命名开关影响。实际绑定始终使用 StationId 和 PointId。
- 型号复制单独勾选“模板配置”后，自动携带所依赖的工位结构和全部测量点来源，并重映射分组规则与最终列的工位 ID。导入其他型号模板不会按名称猜测匹配。
- 当前不包含公式、多数据表、汇总、自动写入或真实生产数据选择。分组定义仅支持版本 5；旧版本和没有分组定义的逐列模板需重新配置。

## 每行数据列与输出位置

在左侧公共字段行打开“数据列”开关，或用“添加字段”选择目录中的属性。固定文本使用“固定内容”添加。字段窗口设置名称、输出位置及固定文本，顺序直接在预览拖拽；固定内容每行重复，内容留空时输出空白单元格；文件属性每行使用本文件值，Chip 属性读取当前行的 Chip。

数据列使用抓手拖拽，插入线指示目标前后位置；没有左右箭头或数字位置输入。工位标题支持整组拖拽，把该工位所有已知列一起移动，保留组内排列及隐藏列位置。分组标题表示连续的同来源列，单列跨组插入后会自动拆分并对齐。排序使用字段、工位和点位的稳定身份，不用表头识别列；修改表头、移动列不改变取值绑定。点击列名或编辑图标打开改名草稿，应用才生效，取消不修改模板。

内容及顺序随模板保存，支持撤销、导入导出、型号复制。`ColumnOrder` 同时记录活动列与暂时隐藏列；编译时先从中取得工位排列，新增指标优先插入同工位的相邻列，保留已有顺序。取消后重新勾选工位、替换整套指标不会恢复目录中的工位顺序，无需增加另一套工位排序配置。

### 每颗 Chip 的业务计算字段

业务先完成判断、汇总或计算，再将结果提供给 `CsvChipInfo` 或带 `ExportName` 的现有结果模型。模板只选择已经声明的字段，不保存回调、公式或判断代码。固定内容用于重复常量，不替代计算结果。

## 结果属性的导出名称

在 `ResultItem` 或其已声明测量集合的结果属性上添加 `ExportName`，模板通过 `ResultExportMetadata` 自动发现导出字段。是否显示只取决于 `ExportName`，无需同时声明 `Grade`。需要参与合格、分档的数值指标再添加 `Grade`：

```csharp
[Grade("中心波长", Id = "wavelength", Unit = "nm")]
[ExportName("WL", Id = "wavelength", DisplayName = "中心波长", Unit = "nm")]
public double? CenterWavelength { get; set; }
```

选择列表显示“中心波长（WL）”，单位为 `nm`；名称、说明、单位及字段 Id 均来自 `ExportName`，不从 `Grade` 或集合标题补充。没有 `ExportName` 的字段不会出现在导出选项中。版本 5 的定义保存 `osa/wavelength` 等稳定身份，集合身份只用于定位配置点，生成输出列时才解析为 `CenterWavelength` 属性路径。保持 `ExportName.Id` 和集合、来源身份不变时，CLR 属性改名无需修改模板；已有手工表头继续保留。正式读取通过 `CsvTemplateStore.LoadAsync()` 按当前元数据重建绑定；直接读取已保存 `Columns` 的外部调用仍使用原文件中的表头及路径。

字符串、日期等仅导出字段直接声明即可：

```csharp
[ExportName("NgCode", DisplayName = "不合格代码")]
public string? NgCode { get; set; }

[ExportName("FileTime", DisplayName = "文件时间")]
public DateTime? FileTime { get; set; }
```

这些字段显示在“普通测试结果”中；已声明点集合元素中的字段显示在“每个测量点的结果”中。ExportName.DisplayName 提供说明，Unit 提供单位；没有说明时只显示名称，不显示重复的“Rank (Rank)”。没有填写 ExportName.Id 时使用 CLR 属性路径作为模板身份；如需重命名 CLR 属性后继续使用已有模板，应显式填写并保持 Id。导出显示不读取 Grade、DisplayNameAttribute 或 DisplayAttribute。数字使用统一数值格式；字符串默认原样输出，日期默认使用 `yyyy-MM-dd HH:mm:ss`。预览会按字段类型生成示例值，真实导出读取实际结果，空值保持空白。


## 结果模型变化与模板校验边界

`CsvTemplateDefinition.Parse` / `Validate` 只校验模板结构：版本、格式、字段名称语法、重复选择，以及模板内部的工位和点位引用。它们不要求指标仍存在于当前 `ResultItem` / `OsaPoint` 中，也不会自动移除任何字段。型号启动读取已保存的最终列和工位依赖，不解析 `Designer` 的指标；模型增删或改名属性不会因此阻断主页。损坏的 JSON 或非法模板结构仍需修复。

字段可用性在模板预览、保存和导出时单独检查。`GetUnavailableMetrics` 根据当前 `ResultExportMetadata` 清单查找不存在的字段以及标量/点位来源发生变化的列，不维护旧字段名单。模板页保留失效字段、列顺序和表头覆盖，并明确列出失效名称；编辑区暂时只显示可用列，保存和导出被禁用，避免静默丢列。打开页面本身不会产生未保存修改。

操作员点击“移除失效字段”后，才从草稿移除相应共用指标和列配置，可撤销/重做，也可从当前指标列表重新选择替代字段。保存通过同目录临时文件原子替换，同时在原文件旁生成 `.backup-时间戳-唯一标识` 备份；备份失败时不覆盖原文件。同步测试条件只处理工位/点位引用，不顺便清理失效字段。型号复制只重映射工位身份，保留当前格式中暂时失效的最终列及分组定义，不重新编译或裁剪指标。

维护时，新增导出字段声明 `[ExportName]`，需要参与数值判定时再声明 `[Grade]` 的稳定身份；删除或改名属性不需要修改模板校验代码。直接使用已保存 `Columns` 导出时，通用解析器按实际记录的属性路径读取，路径不存在会报告具体列并保留目标文件。删除指标或改变稳定身份的业务含义无法自动推断，应在模板页重新选择。验证时使用任意未知指标而非固定历史名称，覆盖主页启动、模板保留、显式清理/撤销、保存及复制型号。

### 格式边界

仅接受版本 5 的编辑定义；旧字段和旧版本不自动升级。旧模板需要重新配置。业务层的低级 CSV 绑定仍可表达通用属性路径；测量模板以稳定 Id 保存选择，并在正式读取时重新编译路径。

编辑页遇到旧格式或缺少编辑定义的保存文件时，删除当前型号的旧模板文件，再按当前工位配置建立版本 5 草稿，不转换旧字段、不显示版本兼容提示，也不提供额外的新建恢复按钮。选好指标和表头后正常保存即可。已保存的版本 5 定义继续保留；文件损坏或读写失败仍显示实际错误。启动读取不重建指标，正式导出只使用已保存的版本 5 定义。

## 实现入口与当前生产接入边界

分组编辑定义在 BarChip.View/Models/CsvTemplateDefinition.cs，Compile 展开最终列，CsvTemplateStore 按型号保存。公共字段数据契约及 CsvFieldMetadata 位于 BarChip.Common/Models/Csv；BarChip.Flow/Export/CsvReportData 在统一入口捕获公共属性及各工位结果快照；CsvExport 仍在 FileOperation。View 和 Flow 复用相同契约，Flow 无需引用 View。

模板页预览和导出示例使用统一文档解析器。生产页当前的结果列表导出仍调用 OperationViewModel.CreateCsv，不会自动套用当前型号模板；正式业务需按 Bar 提供真实历史元数据与 Chip 行后调用 ExportDocumentAsync。原理及稳定身份设计见 [综合技术说明](../../PROJECT_GUIDE.md)。

测量点列名直接使用 ExportName.Name（中文命名模式使用 ExportName.DisplayName），再按模板配置组合工位、点序号和条件，不添加集合 Id 或集合标题，例如 `N_WL0_100mW`、`N_Vf0_10mA`。编号在各配置来源内部计算，取值仍按 PointId。不同集合需要区分表头时，在 ExportName 中声明各自的名称或手工覆盖表头。
