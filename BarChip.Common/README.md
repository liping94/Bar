# BarChip.Common

面向 `net6.0` 的公共模型和业务规则，不依赖 WPF。包含应用信息、计量条件基础类型、属性映射工具和测试结果模型。

`ResultItem` 是一份测试结果，`OsaPoint` 是带稳定 `PointId` 的光谱结果。`Snapshot` 保留当前数据副本，避免后续测试修改历史记录。`GradeAttribute` 声明可判定指标及显示说明，`ExportNameAttribute` 声明可导出属性的名称。

`IResultEvaluationSettings` 供工位配置创建合格与分档计划，`ResultEvaluationExtensions` 为结果提供调用入口。合格使用闭区间 `[Min, Max]`，分档使用左闭右开 `[Min, Max)`；空计划、无效数据和多重匹配保留各自状态。分档结果不自动替代整颗 Chip 的最终合格结论。

批量使用相同规则时，预先创建计划，再调用接收计划的重载。异常及配置校验由调用层处理，不将缺失值默认为零。

详细调用见 [合格与分档 Action 接入](../BarChip.View/合格条件与分档Action接入说明.md)，整体数据流见 [综合说明](../PROJECT_GUIDE.md)。构建：`dotnet build BarChip.Common/BarChip.Common.csproj`；判定回归位于 `BarChip.View.Tests`。
