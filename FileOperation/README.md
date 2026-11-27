# FileOperation

面向 `net6.0` 的文件访问模块，提供 JSON 本地配置、INI 和 CSV 导出。

`LocalStorage` 默认使用 `%LOCALAPPDATA%/Pss/Storage`，按文件路径使用异步锁，先写临时文件再替换目标文件。序列化使用 Newtonsoft.Json，并保留配置中派生类型的恢复能力。`IniFile` 封装 Windows INI 读写接口。

CSV 有两套明确的入口：

| 接口 | 用途 |
| --- | --- |
| `ICsvExport` / `CsvProfile` | 普通或多工位聚合记录的列配置，保留原有追加写入规则 |
| `ICsvDocumentExport` / `CsvDocumentTemplate` | 文件说明区、空行及数据列组成的完整报告，预览与导出共用解析器 |

文件模块接收调用方提供的模板、文件信息及数据行。`BarChip.Common` 声明字段特性，`BarChip.View` 构建可选字段和编辑定义，`BarChip.Flow/Export` 将实测数据转换为通用 CSV 输入。扩展报告列见[模板字段与数据填充](../BarChip.View/模板字段与数据填充说明.md)。

使用示例见 [CSV 导出](Csv/README.md)、[CSV 文件模板](Csv/DOCUMENT_TEMPLATE.md)。整体原理见 [综合说明](../PROJECT_GUIDE.md)。构建：`dotnet build FileOperation/FileOperation.csproj`；修改导出逻辑后检查生成文件的表头、格式和转义。
