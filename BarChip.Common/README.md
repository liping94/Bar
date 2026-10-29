# BarChip.Common

面向 `net6.0` 的公共模型和业务规则，不依赖 WPF。包含应用信息、计量条件基础类型、属性映射工具和测试结果模型。

`BarInfo`、`ChipInfo` 组织实物身份和运行数据。`ResultItem` 是一颗 Chip 在一个工位的一次完整测试记录，直接映射 `TestResult`；`BarTestRun` 固定本轮计划，`ChipTestSummary` 保存全工位结论及所采用的结果 ID。详细字段职责、重测规则和接入示例见 [测试数据模型说明](测试数据模型说明.md)。这些模型不自动接入插入流程。

`OsaPoint` 是带稳定 `PointId` 的光谱结果。`Snapshot` 保留当前记录身份并深拷贝测量集合，避免后续测试修改历史记录。`GradeAttribute` 声明可判定指标及显示说明，`ExportNameAttribute` 声明可导出属性的名称。

`IResultEvaluationSettings` 供工位配置创建合格与分档计划，`ResultEvaluationExtensions` 为结果提供调用入口。合格使用闭区间 `[Min, Max]`，分档使用左闭右开 `[Min, Max)`；空计划、无效数据和多重匹配保留各自状态。分档结果不自动替代整颗 Chip 的最终合格结论。

批量使用相同规则时，预先创建计划，再调用接收计划的重载。异常及配置校验由调用层处理，不将缺失值默认为零。

详细调用见 [合格与分档 Action 接入](../BarChip.View/合格条件与分档Action接入说明.md)，整体数据流见 [综合说明](../PROJECT_GUIDE.md)。构建：`dotnet build BarChip.Common/BarChip.Common.csproj`。

## 声明式测量集合

ResultItem 的可扩展点集合统一写入 MeasurementData JSON 列，强类型集合使用 NotMapped、JsonIgnore。集合和指标用稳定 Id 保存，新增集合不增加数据库列，Snapshot 自动复制数据属性。现有数据库不会自动迁移或删除旧列。详见 [从零接入测量集合](../BarChip.View/分档扩展与集合来源接入说明.md)。
