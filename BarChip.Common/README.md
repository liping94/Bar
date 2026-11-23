# BarChip.Common

面向 `net6.0` 的公共模型和业务规则，不依赖 WPF。包含应用信息、计量条件基础类型、属性映射工具和测试结果模型。

`Serialization/ConfigurationSnapshot.Capture` 按 JSON 配置契约创建独立副本，供型号复制、生产准备和流程试运行共同使用。它保留派生配置类型，不依赖 Flow 或 View。结果数据的反射复制继续使用 `Models/DataSnapshot`。

## CSV 公共数据

`Models/Csv/` 定义 `CsvFileInfo`、`CsvChipInfo`、`CsvFieldAttribute`、`CsvChipRecord` 和 `CsvStationResult`，供 Flow Action 与 WPF 模板页共同使用。`CsvFieldMetadata` 从固定模型上的属性标注发现字段，Flow 捕获属性值，View 补充本地化标题和模板绑定；属性只声明一次。

Common 不引用 View、Flow、FileOperation 或语言类库。`CsvFieldAttribute.LabelKey` 仅保存资源键，界面负责解析文字；`CsvReportData` 的结果校验、快照及通用 CSV 输入转换放在 `BarChip.Flow/Export/`，写入器保留在 FileOperation。新增公共字段只在这里声明属性及 `CsvField`，然后由业务填值，无需在界面和流程中各维护一份字段清单。每次导出的文件和 Chip 数据应独立创建，不注册为单例。完整调用见 [模板字段与数据填充](../BarChip.View/模板字段与数据填充说明.md)。

## 测试结果与判定

`BarInfo`、`ChipInfo` 组织实物身份和运行数据。`ResultItem` 是一颗 Chip 在一个工位的一次完整测试记录，直接映射 `TestResult`；`BarTestRun` 固定本轮计划，`ChipTestSummary` 保存全工位结论及所采用的结果 ID。详细字段职责、重测规则和接入示例见 [测试数据模型说明](测试数据模型说明.md)。生产入口通过 Flow 的 ProductionResultStore 保存轮次与逐颗结果；模型本身保持不依赖存储实现。

`OsaPoint` 是带稳定 `PointId` 的光谱结果。`Snapshot` 保留当前记录身份并深拷贝测量集合，避免后续测试修改历史记录。`GradeAttribute` 声明可判定的数值指标及显示说明；`ExportNameAttribute` 独立声明可导出属性，字符串、日期等字段无需添加 `Grade`。`ResultExportMetadata` 发现 `ResultItem` 及已声明点集合中的导出字段；仅有 `Grade` 而没有 `ExportName` 的字段不出现在导出列表中。

导出名称、说明、单位和字段身份统一由 `ExportName` 提供，例如 `[ExportName("Ith", Id = "ith", DisplayName = "阈值电流", Unit = "mA")]`。`DisplayName` 未填写时只显示导出名称，避免重复的 `Rank (Rank)`；`Id` 未填写时使用属性路径，填写后重命名 CLR 属性仍可保持模板身份。`Grade` 的字段说明、单位和指标 Id 不参与导出展示或字段身份计算；已声明点集合的身份只用于绑定结果，不自动拼入选项说明或输出表头。数值沿用模板的小数位数，字符串默认原样输出，日期默认使用 `yyyy-MM-dd HH:mm:ss`，均可在列设置中覆盖。

`IResultEvaluationSettings` 供工位配置创建合格与分档计划，`ResultEvaluationExtensions` 为结果提供调用入口。合格使用闭区间 `[Min, Max]`，分档使用左闭右开 `[Min, Max)`；空计划、无效数据和多重匹配保留各自状态。分档结果不自动替代整颗 Chip 的最终合格结论。

批量使用相同规则时，预先创建计划，再调用接收计划的重载。异常及配置校验由调用层处理，不将缺失值默认为零。

详细调用见 [合格与分档 Action 接入](../BarChip.View/合格条件与分档Action接入说明.md)，整体数据流见 [综合说明](../PROJECT_GUIDE.md)。构建：`dotnet build BarChip.Common/BarChip.Common.csproj`。

## 声明式测量集合

ResultItem 的可扩展点集合统一写入 MeasurementData JSON 列，强类型集合使用 NotMapped、JsonIgnore。集合和指标用稳定 Id 保存，新增集合不增加数据库列，Snapshot 自动复制数据属性。现有数据库不会自动迁移或删除旧列。详见 [从零接入测量集合](../BarChip.View/分档扩展与集合来源接入说明.md)。
