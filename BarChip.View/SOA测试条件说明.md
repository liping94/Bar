# SOA 测试条件

在「测试参数」选定工位后打开「SOA 测试条件」，从上方按序号选取条件。同行右侧的图标用于新增、复制和删除条件。左侧设置电流、时序、LD 电源和 EA 偏置，并预览扫描点数与时序。EA 偏置关闭时，数值框保留在原位并禁用。右侧编辑定点，曲线计算位于定点表下方。窄窗口上下排列。

- 关闭扫描后保留扫描参数。EA 偏置可关闭，也可输入电流（mA）或电压（V）。切换偏置方式后重新填值。
- LiPo、前光 Kink 和 Rs 各占一行。计算区间可按电流或功率设置，切换依据后保留两套范围。
- 新增定点会滚动并聚焦新行。删除使用主窗口确认提示。各行的 Po、Vf、Im 输出在各自的条件组内编号。
- 「保存全部」和 `Ctrl+S` 校验启用工位的各轮条件，字段错误显示在输入框旁。

## 实现与维护

`SoaConditionViewModel` 继承 `StationPageViewModel`，按工位编辑 `StationTestSettings.SoaConditions` 中的选中条件。数值输入允许暂时留空，保存与运行配置快照共享同一组配置校验。电流使用 mA、时序使用 μs、EA 偏置按模式使用 mA 或 V，计算区间分别使用 mA 或 mW。

SOA 电流档位来自工位设置中「SOA 输出」分配的源表。档位选择独立保存，候选来自 `SourceRangeSelections`，随硬件配置更新和型号复制流程协调。

接入 SOA Action 时，用节点手填的组索引调用 `context.GetData<OperationRunData>().Settings.GetSoaCondition(index)`，从 1 开始取值。`SoaConditionViewModel` 负责编辑和预览，实际扫描、定点计算和结果写入由接入 SOA 的业务动作完成。接入步骤见[新增 Action](../PROJECT_GUIDE.md#11-新增-action-并接入曲线)。

`SoaParameterPreview` 按固定步长计算示意图，点数从起点算到不超过终点的最后一个采样点。较长扫描使用代表性阶梯，脉冲占空比由脉冲宽度除以周期得到。实际采样、计算和结果写入由后续接入的 SOA 设备 Action 完成。
