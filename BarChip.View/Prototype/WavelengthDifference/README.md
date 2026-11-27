# 光谱波长差规则配置原型

双击 `index.html` 可在浏览器中运行。页面预置三个可编辑的测试点和两条可删除的示例规则。刷新恢复初始配置。

## 交互

- 在当前工位的光谱测试点表旁配置波长差规则。每条规则有名称、启用状态、被减点和减数点，可新增、编辑、交换点位或删除。新规则的两个点位由用户选择。窄屏将两张表纵向排列。
- 两个下拉框直接显示当前工位测试点列表的「名称」列。示例采用项目默认名称 `Osa0`、`Osa1`、`Osa2`。新增、改名和删除测试点会同步更新选项。删除被引用的点位会先确认，受影响的启用规则在对应字段提示重新选择。
- 本页只配置规则。运行时产生的差值、Sλ 统计值和 Stopband 属于测试结果。Sλ 的统计口径和 Stopband 公式待确认。

## WPF 实现

- 在 `SpectralConditionView` 的测试点区旁新增规则列表，沿用 `ContainerFrame` 和共享表格、选择框样式。由 `SpectralConditionViewModel` 提供规则行、点位选项和校验状态，新增和删除通过命令绑定。
- 点位选项复用 `SpectralMetering.Points`，显示选中项的 `Name`，内部保存该项已有的 `PointId`。规则随 `Station.SpectralCondition` 走现有保存入口。保存时校验启用规则的两端均存在且不同，以及规则名称在当前工位内唯一。删除引用点的确认沿用 `HomePage` Token。
- 在对应 OSA 采集之后加入「波长差计算」。动作按两个点位的 `PointId` 从当前 Chip 的 `OsaPoints` 读取中心波长，每条启用规则写入 `ResultItem.WavelengthDifferences` 一行。脚本可调用 `data.Result.GetWavelengthDifference("DCwl1")` 读取差值，单位为 nm。规则改名后，引用旧名称的脚本需要同步更新，历史结果仍使用测试当时的名称。
