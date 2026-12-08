# BarChip.Common

面向 `net6.0` 的公共模型和业务规则，不依赖 WPF。包含应用信息、计量条件基础类型、属性映射工具和测试结果模型。

`Serialization/ConfigurationSnapshot.Capture` 按 JSON 配置契约创建独立副本，供型号复制、生产准备和流程试运行共同使用。它保留派生配置类型，不依赖 Flow 或 View。结果数据的反射复制继续使用 `Models/DataSnapshot`。

EA 点的 `Copy(pointId)` 复用 `DataSnapshot.Copy` 复制全部可写属性，再设置目标身份；编辑继续传入原 `PointId`，复制新增时传入新值。该方式不复制事件订阅，新增配置字段无需维护手工赋值清单。

## 界面与 Action 共用配置

`Models/Conditions/` 的 LIV、EA、计量、光谱、温控和校准模型由界面与 Action 共用，命名空间为 `BarChip.Common.Models.Conditions`。`StationTestSettings` 保留在 `BarChip.Common.Models`，统一组织这些配置，View 的工位模型继承它并增加宿主属性。LIV、EA 和 SOA 分别按页签顺序保存于 `LivConditions`、`EaConditions` 和 `SoaConditions`，通过对应的 `Get*Condition(index)` 从 1 开始取值。LIV、EA 和 SOA 条件继承 `TestConditionConfiguration`，通过可选的 `Name` 保存页签自定义名称，未填写时由界面按顺序显示默认编号。每组 LIV 的计量类别保存在自己的 `Metering`，各组的 Vf 点由 `LivVfPoints` 汇总，来源标识为 `vf`。宿主按 JSON 契约捕获配置快照，`PrepareForRun()` 验证并整理点位顺序，动作通过运行数据读取该快照。

WPF 页面引用校准、EA 扫描、LIV 时序和温控等条件枚举时，XAML 命名空间使用 `clr-namespace:BarChip.Common.Models.Conditions;assembly=BarChip.Common`。移动模型后应同步更新 `x:Static` / `x:Type` 的引用并重新生成解决方案，避免出现 MC3050 类型不存在错误。

`ConfigurationSnapshot.Capture` 按配置的 JSON 契约深复制，保留派生条件类型和点位身份。各根 Bar 的运行数据读取同一任务的工位快照。通知基类 `ObservableConfiguration` 只依赖 `INotifyPropertyChanged`，颜色与本地化校验保留在 View。详细调用与维护见 [Action 运行参数接入说明](../BarChip.Flow/运行参数接入说明.md)。

## CSV 公共数据

`Models/Csv/` 定义 `CsvFileInfo`、`CsvChipInfo`、`CsvChipRecord` 和 `CsvStationResult`，供 Flow Action 与 WPF 模板页共同使用。`CsvFieldMetadata` 从文件和 Chip 模型上的 `[DataField]` 发现字段身份和属性路径，Flow 按路径捕获属性值，View 使用稳定 ID 绑定字段并解析标题资源。

Common 不引用 View、Flow、FileOperation 或语言类库。`DataFieldAttribute` 的 `DisplayName` 和 `CsvHeader` 可使用资源键，由界面解析。`CsvReportData` 的结果校验、快照及通用 CSV 输入转换放在 `BarChip.Flow/Export/`，写入器保留在 FileOperation。新增公共字段时，在模型上声明 `[DataField]` 并由业务填值。工位和测点条件也使用该特性，字段发现缓存类型结构，数值从当前工位配置或运行快照读取。每次导出的文件和 Chip 数据应独立创建，不注册为单例。完整调用见 [模板字段与数据填充](../BarChip.View/模板字段与数据填充说明.md)。

## 测试结果与判定

`BarInfo`、`ChipInfo` 组织实物身份和运行数据。`ResultItem` 映射 `TestResult`，表示一颗 Chip 在一个工位的测试记录。`BarTestRun` 保存本轮计划和状态。`ChipTestSummary` 提供全工位汇总扩展模型，生产库由 Flow 的 `ProductionResultStore` 保存前两种实体。字段定义和复测规则见[测试数据模型说明](测试数据模型说明.md)。

`OsaPoint` 是带稳定 `PointId` 的光谱结果。`Snapshot` 保留记录身份并深拷贝测量集合。`[DataField]` 声明结果 ID、显示名称、单位和可选的 CSV 表头。`ResultMetadata` 供 CSV、结果列表、合格条件及分档共用，数值默认可用于规则。`[ResultCollection]` 声明点结果集合，`MeasurementData` 按集合 ID 和字段 ID 保存。

文件信息、Chip 公共信息、测试条件和实测结果统一使用 `[DataField]`。`CsvHeader` 可自定义默认列名，省略时使用显示名。已保存的模板以稳定的字段 ID 恢复结果绑定。数值沿用模板的小数位数，字符串默认原样输出，日期默认使用 `yyyy-MM-dd HH:mm:ss`，均可在列设置中覆盖。

`IResultEvaluationSettings` 供工位配置创建合格与分档计划，`ResultEvaluationExtensions` 为结果提供调用入口。合格使用闭区间 `[Min, Max]`，分档使用左闭右开 `[Min, Max)`；空计划、无效数据和多重匹配保留各自状态。分档结果不自动替代整颗 Chip 的最终合格结论。

批量使用相同规则时，预先创建计划，再调用接收计划的重载。异常及配置校验由调用层处理，不将缺失值默认为零。

详细调用见 [合格与分档 Action 接入](../BarChip.View/合格条件与分档Action接入说明.md)，整体数据流见 [综合说明](../PROJECT_GUIDE.md)。构建：`dotnet build BarChip.Common/BarChip.Common.csproj`。

## 声明式测量集合

`ResultItem` 的可扩展点集合统一写入 `MeasurementData` JSON 列，强类型集合使用 `NotMapped`、`JsonIgnore`。集合和指标用稳定 ID 保存，新集合和点成员沿用同一列。`Snapshot` 自动复制数据属性。单值属性映射 SQL 列，已有库新增标量字段需要显式调整结构。见[单值和点集合完整示例](../PROJECT_GUIDE.md#10-新增字段与测量点)。
