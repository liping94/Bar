# CSV 数据导出

需要在表头前输出时间、人员等说明行时，使用独立的 [CSV 文件模板](DOCUMENT_TEMPLATE.md)。新模板通过稳定工位／点位身份取值，并提供完整文件预览；本文介绍的原有接口和配置继续兼容。

`CsvExport` 用一个 JSON 文件决定 CSV 的列、列顺序、表头和取值属性。业务代码只传入已有的数据对象或匿名对象，不需要为 CSV 额外定义导出模型，也不需要手动组装前缀字典。

适用两种场景：

1. 普通导出：一个对象写成一行。
2. 聚合导出：一根 bar 的公共信息加上多次测试结果，合并写成一行。

## 1. 准备工作

项目引用 `FileOperation` 后，引入命名空间：

```csharp
using FileOperation.Csv;
```

创建导出器：

```csharp
var exporter = new CsvExport();
```

配置文件和输出 CSV 路径都可以使用绝对路径或相对路径。建议把 JSON 配置放到项目的 `Configs` 目录，并设置为复制到输出目录。

## 2. JSON 配置说明

下面是一个完整的聚合导出配置，保存为 `bar-export.json`：

```json
{
  "splitChar": ",",
  "headerJoinChar": "_",
  "prefix": ["H", "N"],
  "items": [
    { "columnName": "Id", "propertyName": "Id" },
    { "columnName": "Tester", "propertyName": "Tester" },
    { "columnName": "a", "propertyName": "A", "side": true },
    { "columnName": "b", "propertyName": "B", "side": true },
    { "columnName": "Name", "propertyName": "Name" },
    { "columnName": "Addr", "propertyName": "Addr" },
    { "columnName": "c", "propertyName": "C", "side": true },
    { "columnName": "d", "propertyName": "D", "side": true }
  ]
}
```

### 配置字段

| 字段 | 是否必填 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `splitChar` | 否 | `,` | CSV 列分隔符，只能是一个字符。 |
| `headerJoinChar` | 否 | `_` | 前缀与 `columnName` 的连接符。 |
| `prefix` | 聚合且有 `side: true` 时需要 | 空数组 | 测试结果数组对应的表头前缀。 |
| `items` | 是 | 无 | CSV 列定义，数组顺序就是最终输出顺序。 |
| `columnName` | 是 | 无 | 表头基础名称。 |
| `propertyName` | 是 | 无 | 从对象读取值的公开属性路径。支持 `Result.Voltage` 这类点分路径。 |
| `side` | 否 | `false` | `false` 从公共对象读取；`true` 从测试结果数组对应项读取。 |

### `propertyName` 如何取值

导出器通过反射读取传入对象的公开实例属性：

```json
{ "columnName": "Id", "propertyName": "Id" }
```

会读取传入对象的 `Id` 属性。

```json
{ "columnName": "Voltage", "propertyName": "Result.Voltage" }
```

会读取传入对象的 `Result.Voltage` 属性。

对象可以是已有业务类型或匿名对象。例如下面两种都可用：

```csharp
new TestData { Id = "BAR-001" }
new { Id = "BAR-001" }
```

注意：当前版本读取的是对象的公开属性，不读取 `Dictionary` 键。配置写了不存在的属性路径时，导出会抛出异常，并指出 CSV 列、属性路径和对象类型。

## 3. 普通导出

普通导出中，配置不能包含 `"side": true`。

### 配置文件：`normal-export.json`

```json
{
  "items": [
    { "columnName": "Id", "propertyName": "Id" },
    { "columnName": "Name", "propertyName": "Name" },
    { "columnName": "Voltage", "propertyName": "Result.Voltage" }
  ]
}
```

### 调用代码

```csharp
await new CsvExport().ExportAsync(
    filePath: @"D:\Export\normal.csv",
    configFilePath: @"D:\Configs\normal-export.json",
    records: new object?[]
    {
        new
        {
            Id = "BAR-001",
            Name = "Test Bar",
            Result = new { Voltage = 3.3m }
        },
        new
        {
            Id = "BAR-002",
            Name = "Second Bar",
            Result = new { Voltage = 3.5m }
        }
    });
```

输出：

```csv
Id,Name,Voltage
BAR-001,Test Bar,3.3
BAR-002,Second Bar,3.5
```

## 4. 聚合导出

聚合导出的一行代表一根 bar：

- `commonData`：该 bar 只出现一次的公共数据，例如 `Id`、`Tester`、`Name`、`Addr`。
- `testResults`：各次测试的结果数组。数组中的对象只需要具备 JSON 内 `side: true` 项要求的属性。

### 调用代码

下面的代码直接匹配第 2 节的 `bar-export.json`：

```csharp
await new CsvExport().ExportAggregateAsync(
    filePath: @"D:\Export\bar.csv",
    configFilePath: @"D:\Configs\bar-export.json",
    commonData: new
    {
        Id = "BAR-001",
        Tester = "Tester-A",
        Name = "Test Bar",
        Addr = "A-01"
    },
    testResults: new object?[]
    {
        new { A = 1, B = 2, C = 21, D = 22 },
        new { A = 3, B = 4, C = 23, D = 24 },
        new { A = 11, B = 12, C = 31, D = 32 }
    });
```

### 前缀与结果数组的对应关系

配置中的前缀为：

```json
"prefix": ["H", "N"]
```

对应规则如下：

| 测试结果 | 使用前缀 | 原因 |
| --- | --- | --- |
| `testResults[0]` | `H` | 使用第一个前缀。 |
| `testResults[1]` | `N` | 使用第二个前缀。 |
| `testResults[2]` | `N` | 前缀已用完，继续使用最后一个前缀。 |
| `testResults[3]` 及之后 | `N` | 始终使用最后一个前缀。 |

因此，不需要在代码中写 `H`、`N`，更不需要构造 `Dictionary<string, ...>`。测试结果的数组顺序由调用方保证。

### 运行时条件后缀

某些测试列需要根据运行时条件追加表头后缀，例如 `N_a_100mA`。条件不写入 JSON，而是在聚合导出时通过可选的 `headerConditions` 字典传入。

字典键格式固定为：

```text
{测试结果下标}:{columnName}
```

其中下标从 `0` 开始，`columnName` 必须与 JSON 中的原始 `columnName` 完全一致。当前配置使用小写 `a/b/c/d`，因此键也使用小写：

```csharp
var headerConditions = new Dictionary<string, string?>
{
    ["0:a"] = "100mA",
    ["1:b"] = "200mA",
    ["2:a"] = "300mA",
    ["0:c"] = "50mA"
};
```

调用时传入：

```csharp
await new CsvExport().ExportAggregateAsync(
    filePath: @"D:\Export\bar.csv",
    configFilePath: @"D:\Configs\bar-export.json",
    commonData: commonData,
    testResults: testResults,
    headerConditions: headerConditions);
```

匹配结果如下：

| 条件键 | 原表头 | 结果表头 |
| --- | --- | --- |
| `0:a -> 100mA` | `H_a` | `H_a_100mA` |
| `1:b -> 200mA` | `N_b` | `N_b_200mA` |
| `2:a -> 300mA` | 第二个 `N_a` | `N_a_300mA` |
| 未匹配的键 | 原表头 | 不变 |

规则：

- 仅 `side: true` 的列会匹配条件；公共列不会追加 condition。
- 字典键不存在、条件值为 `null`、空字符串或空白字符串时，表头不变。
- 字典中不存在实际列的键会被忽略，不报错。
- 条件值会拼接在表头末尾，使用 `headerJoinChar`。连接符是 `_` 时为 `N_a_100mA`，连接符是 `-` 时为 `N-a-100mA`。
- 条件值不能包含换行符。
- `0:a` 与 `0:A` 是不同键；字典键使用 `columnName`，不是 `propertyName`。
- 多个同名基础表头可通过不同结果下标区分，例如 `1:a` 和 `2:a` 可分别生成不同的两个 `N_a` 条件后缀。

条件会参与追加写入的表头校验。首次写入使用 `N_a_100mA` 后，后续追加必须使用相同条件生成相同表头；使用 `N_a_200mA` 会被拒绝。批量聚合中的所有行共用同一份 `headerConditions`，不能为每行传不同条件。

### `side` 区块与列顺序

`items` 中连续的 `side: true` 项会组成一个展开区块。导出器严格保留区块和普通列在 JSON 中的位置。

当前配置含有两个区块：

```text
Id, Tester, [a, b], Name, Addr, [c, d]
```

传入 3 个测试结果后，表头为：

```csv
Id,Tester,H_a,H_b,N_a,N_b,N_a,N_b,Name,Addr,H_c,H_d,N_c,N_d,N_c,N_d
```

数据行是：

```csv
BAR-001,Tester-A,1,2,3,4,11,12,Test Bar,A-01,21,22,23,24,31,32
```

其中：

- `Id`、`Tester`、`Name`、`Addr` 从 `commonData` 读取。
- `H_a` 从 `testResults[0].A` 读取。
- 第一个 `N_a` 从 `testResults[1].A` 读取。
- 第二个 `N_a` 从 `testResults[2].A` 读取。
- `H_c` 从 `testResults[0].C` 读取。
- `N_d` 从对应测试结果对象的 `D` 属性读取。

前缀重复时，CSV 表头也会重复，例如两个 `N_a`。这是预期行为，按列位置区分第 2 次和第 3 次测试结果。

### 没有测试结果

当 `testResults` 为空时，不会生成任何 `side: true` 列，只输出普通公共列。例如只输出：

```csv
Id,Tester,Name,Addr
```

## 5. 批量聚合导出

多根 bar 使用同一份配置和同一个表头时，使用 `CsvAggregateRecord`：

```csharp
var rows = new[]
{
    new CsvAggregateRecord(
        commonData: new { Id = "BAR-001", Tester = "A", Name = "Bar 1", Addr = "A-01" },
        testResults: new object?[]
        {
            new { A = 1, B = 2, C = 21, D = 22 },
            new { A = 3, B = 4, C = 23, D = 24 }
        }),
    new CsvAggregateRecord(
        commonData: new { Id = "BAR-002", Tester = "A", Name = "Bar 2", Addr = "A-02" },
        testResults: new object?[]
        {
            new { A = 5, B = 6, C = 25, D = 26 },
            new { A = 7, B = 8, C = 27, D = 28 }
        })
};

await new CsvExport().ExportAggregateAsync(
    filePath: @"D:\Export\batch.csv",
    configFilePath: @"D:\Configs\bar-export.json",
    records: rows);
```

同一个批次中，每条 `CsvAggregateRecord` 的 `testResults` 数量必须相同；否则无法生成统一表头，导出会报错。

## 6. 覆盖与追加写入

默认覆盖目标文件：

```csharp
await exporter.ExportAsync(csvPath, configPath, records);
```

追加到已有文件：

```csharp
await exporter.ExportAsync(
    csvPath,
    configPath,
    records,
    new CsvWriteOptions { Append = true });
```

追加规则：

1. 文件不存在或文件为空：先写表头，再写数据。
2. 文件已有表头：只追加数据行，不重复写表头。
3. 当前 JSON 和测试结果数量生成的表头，必须与文件已有表头完全一致，否则抛出异常。
4. 重复表头也按列位置比较。例如 `N_a,N_a` 与 `N_a,N_a` 可以追加，但不能追加到只有一个 `N_a` 的文件。

测试结果数量会影响聚合表头。聚合追加时，请保证本次 `testResults` 数量与首次创建该 CSV 时一致。

## 7. 输出格式与常见问题

- 输出编码为 UTF-8 BOM，可直接用 Excel 打开中文。
- 包含逗号、双引号或换行的值会自动按 CSV 规则转义。
- `null` 属性值输出为空单元格。
- `propertyName` 路径不存在时会抛出异常；检查 JSON 中的属性名是否与传入对象一致。
- 普通导出配置中出现 `side: true` 时会抛出异常；这种配置应使用聚合导出 API。
- 聚合配置存在 `side: true`、同时 `testResults` 非空但 `prefix` 未配置时会抛出异常。

## 8. 最小可运行验证

仓库已有真实 JSON 配置测试，可直接运行：

```powershell
dotnet run --project FileOperation.Tests\FileOperation.Tests.csproj
```

其中聚合示例配置在 `FileOperation.Tests/Configs/aggregate.json`，测试调用在 `FileOperation.Tests/Program.cs`。


## 完整文件模板

说明区、公共对象来源、按工位和测量点取值的完整 CSV 报告使用独立的 ICsvDocumentExport。它与本页普通/聚合列导出的追加语义不同。见 [文件模板说明](DOCUMENT_TEMPLATE.md)；项目职责见 [FileOperation](../README.md)，整体机制见 [综合技术说明](../../PROJECT_GUIDE.md)。
