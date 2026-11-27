# SOA 测试条件

在「测试参数」选定工位后打开「SOA 测试条件」。电流、时序、LD 电源与 EA 偏置在扫描区编辑，右侧预览按当前参数显示电流阶梯、预计点数及连续或脉冲时序。窄窗口将预览和下方列表纵向排列。

- 关闭扫描后保留扫描参数。切换扫描模式或 EA 状态会显示当前生效的字段。
- LiPo、前光 Kink 和 Rs 各占一行。计算区间可按电流或功率设置，切换依据后保留两套范围。
- 定点列表直接编辑指定电流。新增定点会滚动并聚焦新行，删除使用垃圾桶图标和主窗口确认提示。各行的 Po、Vf、Im 输出编号保持稳定。
- 「保存全部」和 `Ctrl+S` 校验所有工位。字段错误显示在输入框旁，保存提示指出有问题的工位。型号复制支持选择 SOA 条件。

## 实现与维护

`SoaConditionViewModel` 继承 `StationPageViewModel`，按工位编辑 `StationTestSettings.SoaCondition`。数值输入允许暂时留空，保存与运行配置快照共享同一组配置校验。电流使用 mA、时序使用 μs、EA 偏置使用 V，计算区间分别使用 mA 或 mW。

SOA 量程跟随工位 LIV 的 LD 源表绑定，量程选择独立保存。候选来自 `SourceRangeSelections`，随硬件配置更新和型号复制流程协调。单源表工位沿用现有绑定同步规则。

Action 用 `context.GetData<OperationRunData>().Settings.SoaCondition` 读取本次工位的 SOA 条件。`SoaConditionViewModel` 负责编辑和预览，实际扫描、定点计算和结果写入由接入 SOA 的业务动作完成。接入步骤见[新增 Action](../PROJECT_GUIDE.md#11-新增-action-并接入曲线)。

`SoaParameterPreview` 按固定步长计算示意图，点数从起点算到不超过终点的最后一个采样点。较长扫描使用代表性阶梯，脉冲占空比由脉冲宽度除以周期得到。当前实现提供工位配置和预览。后续 SOA 设备 Action 可读取运行快照中的 `SoaCondition`，根据设备能力定义实际采样、计算和结果写入规则。
