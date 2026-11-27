# BarChip.Common

面向 `net6.0` 的公共模型和业务规则，不依赖 WPF。包含应用信息、计量条件基础类型、属性映射工具和测试结果模型。

`Serialization/ConfigurationSnapshot.Capture` 按 JSON 配置契约创建独立副本，供型号复制、生产准备和流程试运行共同使用。它保留派生配置类型，不依赖 Flow 或 View。结果数据的反射复制继续使用 `Models/DataSnapshot`。

## 界面与 Action 共用配置

`Models/Conditions/` 的 LIV、EA、计量、光谱、温控和校准模型由界面与 Action 共用，命名空间为 `BarChip.Common.Models.Conditions`。`StationTestSettings` 保留在 `BarChip.Common.Models`，统一组织这些配置，View 的工位模型继承它并增加宿主属性。Vf 是 `MeteringCondition` 中 `DataType.Vf` 类别的测算点，来源标识为 `vf`。普通业务属性只声明一次，保存与 `StationTestSettings.Capture()` 自动遵循 JSON 契约，无需逐字段映射。

WPF 页面引用校准、EA 扫描、LIV 时序和温控等条件枚举时，XAML 命名空间使用 `clr-namespace:BarChip.Common.Models.Conditions;assembly=BarChip.Common`。移动模型后应同步更新 `x:Static` / `x:Type` 的引用并重新生成解决方案，避免出现 MC3050 类型不存在错误。

`Capture()` 只复制共用业务配置，保留派生点类型和稳定身份，对副本按 Index 稳定排序；运行数据构造时创建独立快照。通知基类 `ObservableConfiguration` 只依赖 `INotifyPropertyChanged`，颜色与本地化校验保留在 View。详细调用与维护见 [Action 运行参数接入说明](../BarChip.Flow/运行参数接入说明.md)。

## CSV 公共数据

`Models/Csv/` 定义 `CsvFileInfo`、`CsvChipInfo`、`CsvChipRecord` 和 `CsvStationResult`，供 Flow Action 与 WPF 模板页共同使用。`CsvFieldMetadata` 从文件和 Chip 模型上的 `[CsvTemplateField]` 发现字段身份和属性路径，Flow 按路径捕获属性值，View 使用稳定 ID 绑定字段并解析标题资源。

Common 不引用 View、Flow、FileOperation 或语言类库。`CsvTemplateFieldAttribute` 的 `Name` 和 `DisplayName` 可使用资源键，由界面解析。`CsvReportData` 的结果校验、快照及通用 CSV 输入转换放在 `BarChip.Flow/Export/`，写入器保留在 FileOperation。新增公共字段时，在模型上声明 `[CsvTemplateField]` 并由业务填值。工位和测点条件也使用该特性，字段发现缓存类型结构，数值从当前工位配置或运行快照读取。每次导出的文件和 Chip 数据应独立创建，不注册为单例。完整调用见 [模板字段与数据填充](../BarChip.View/模板字段与数据填充说明.md)。

## 测试结果与判定

`BarInfo`、`ChipInfo` 组织实物身份和运行数据。`ResultItem` 映射 `TestResult`，表示一颗 Chip 在一个工位的测试记录。`BarTestRun` 保存本轮计划和状态。`ChipTestSummary` 提供全工位汇总扩展模型，生产库由 Flow 的 `ProductionResultStore` 保存前两种实体。字段定义和复测规则见[测试数据模型说明](测试数据模型说明.md)。

`OsaPoint` 是带稳定 `PointId` 的光谱结果。`Snapshot` 保留当前记录身份并深拷贝测量集合，避免后续测试修改历史记录。`GradeAttribute` 声明可判定的数值指标及显示说明；`CsvTemplateFieldAttribute` 声明可导出属性，字符串、日期等字段无需添加 `Grade`。`ResultExportMetadata` 发现 `ResultItem` 及已声明点集合中的导出字段；仅有 `Grade` 而没有 `CsvTemplateField` 的字段不出现在导出列表中。

导出名称、说明、单位和字段身份统一由 `CsvTemplateField` 提供，例如 `[CsvTemplateField("Ith", Id = "ith", DisplayName = "阈值电流", Unit = "mA")]`。`DisplayName` 未填写时只显示导出名称，避免重复的 `Rank (Rank)`；`Id` 未填写时使用属性路径，填写后重命名 CLR 属性仍可保持模板身份。`Grade` 的字段说明、单位和指标 Id 不参与导出展示或字段身份计算；已声明点集合的身份只用于绑定结果，不自动拼入选项说明或输出表头。数值沿用模板的小数位数，字符串默认原样输出，日期默认使用 `yyyy-MM-dd HH:mm:ss`，均可在列设置中覆盖。

`IResultEvaluationSettings` 供工位配置创建合格与分档计划，`ResultEvaluationExtensions` 为结果提供调用入口。合格使用闭区间 `[Min, Max]`，分档使用左闭右开 `[Min, Max)`；空计划、无效数据和多重匹配保留各自状态。分档结果不自动替代整颗 Chip 的最终合格结论。

批量使用相同规则时，预先创建计划，再调用接收计划的重载。异常及配置校验由调用层处理，不将缺失值默认为零。

详细调用见 [合格与分档 Action 接入](../BarChip.View/合格条件与分档Action接入说明.md)，整体数据流见 [综合说明](../PROJECT_GUIDE.md)。构建：`dotnet build BarChip.Common/BarChip.Common.csproj`。

## 声明式测量集合

`ResultItem` 的可扩展点集合统一写入 `MeasurementData` JSON 列，强类型集合使用 `NotMapped`、`JsonIgnore`。集合和指标用稳定 ID 保存，新集合和点成员沿用同一列。`Snapshot` 自动复制数据属性。单值属性映射 SQL 列，已有库新增标量字段需要显式调整结构。见[单值和点集合完整示例](../PROJECT_GUIDE.md#10-新增字段与测量点)。
