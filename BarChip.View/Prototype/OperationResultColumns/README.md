# 测试记录列设置方案

直接用 Edge 或 Chrome 打开 [index.html](index.html)。页面使用离线模拟记录，打开后可立即调整右侧的列设置。表格实时预览，点「保存设置」把布局保存到当前浏览器。点击任一测量值可查看该条记录的判定明细。

## 原型对应的改造前列来源

| 列 | 来源 |
| --- | --- |
| `Time`、`Station`、`Slot`、`Bar`、`Chip`、`Evaluation`、`Property binning` | [OperationView.xaml](../../Views/OperationView.xaml) 的 `ResultGrid` 写了固定列。`Bar` 和 `Chip` 是字面值，其余表头从 [语言字典](../../../BarChip.Language/Languages/en-US.xaml) 的资源键获取。 |
| Ith 等单值及光谱点、Vf 点等结果 | [OperationResultRowViewModel.cs](../../ViewModels/Operation/OperationResultRowViewModel.cs) 通过 `ResultExportMetadata` 读取 `[CsvTemplateField]` 的显示名称和单位。表头格式为「指标 / 单位」或「测点 · 指标 / 单位」。Ith 对应 [ResultItem.Ith](../../../BarChip.Common/Models/ResultItem.cs) 的 `DisplayName = "阈值电流"`、`Unit = "mA"`，表头再按当前语言翻译。 |

[OperationViewModel.RefreshResults()](../../ViewModels/OperationViewModel.cs) 将筛选后的最新 200 行包含的结果列合并去重，[OperationResultColumns](../../Uc/OperationResultColumns.cs) 把这些列附加到固定列后。Ith 是可空标量，只有当前这些记录里至少一行有值时，原来的表格才会自动追加它。

## WPF 实现

正式功能见 [测试记录列设置](../../测试记录列设置说明.md)。下文记录早期 HTML 中的交互和数据示例。

## 早期原型的接入设想

1. **测试记录工具栏增加「列设置」**。候选包括基础列、`ResultExportMetadata` 的标量字段，以及用当前型号各工位配置点展开的集合字段。保存显示顺序、可见性、可选别名、颜色规则及配色。列清单以配置为准，首条记录产生前就可显示。未填别名时使用当前语言的默认名称。
2. **以测试型号为配置范围**。建议将列定义数组作为 `ProcessCondition` 下独立的显示配置，随型号保存，并接入型号复制。基础列使用稳定的内部键。Ith 等标量使用 `MetricId`，集合字段使用 `CollectionId`、`PointId` 和 `MetricId`。候选列表用工位、测点名称辅助识别重名项。新增结果字段继续声明 `[CsvTemplateField]`，需要引用合格结论的数值字段还要声明 `[Grade]`。表格和判定的数据身份分别来自这两份元数据，通过实际结果成员及测点对应。Ith 的两个 ID 都是 `ith`。
3. **在 `OperationViewModel` 统一生成列定义**。列设置由专用 ViewModel 编辑，保存后立即更新列定义。`OperationResultRowViewModel` 提供数值、字体状态和提示明细，`OperationResultColumns` 附加属性按定义创建列并选择共享模板，保留现有整颗判定和分档摘要的展示。无记录时保留已配置的表头。测点已删除时，在设置中标为不可用并允许移除，表格没有该列的数据时显示 `—`。
4. **提供三种显示规则**。默认文字颜色、按当前指标的合格结论、自定义数值区间。自定义区间包含上下限，直接对该列原始值着色。列设置的作用范围为表格呈现，生产合格条件、Chip 判定、分档及测试记录 CSV 继续由各自现有入口负责。

### 按指标的合格结论着色

直接读取该行快照的 `Qualification.Items`，匹配当前字段对应的 `GradeMetricTarget`。每条明细已包含实测值、上下限和结论。当前工位的实际范围随记录保存，同一列可正确展示不同工位和不同批次的判定。

| 同一指标的明细 | 默认字体颜色 | 单元格提示 |
| --- | --- | --- |
| 至少一条明细且全部通过 | 绿色 | 合格 |
| 至少一条越界 | 红色 | 不合格 |
| 至少一条缺测或无效 | 红色 | 缺测或无效，缺测值显示 `—` |
| 无匹配的明细 | 中性灰色 | 未判定 |

同一指标同时出现无效和越界时，摘要优先显示「缺测或无效」，展开仍显示每一条结果。用户可分别调整合格、不合格和未判定的字体颜色。默认绿红取自项目主题语义色。自定义区间模式下，缺测或无效使用中性色。

## 可验证的示例

- **Chip 07** 的 Ith 为 `54.2 mA`，在本次合格范围 `15–60 mA` 内，字体为绿色。它的中心波长越界，整颗 Chip 显示 `NG`。添加「光谱点 1 · 中心波长」列并选同一种规则，可同时看到绿色 Ith 和红色波长。
- **Chip 06** 的 Ith 为 `62.8 mA`，超出该记录的 `20–55 mA`，字体为红色。
- **Chip 05** 有 Ith 数据但没有对应判定明细，显示灰色数值。**Chip 04** 有 Ith 合格条件但缺测，显示红色 `—`。**Chip 03** 有两条 Ith 条件，并且实测值刚好等于其中一条上限，仍为绿色。
- 把 Ith 改为「自定义数值区间（仅显示）」并填 `20–50`，可看到 Chip 07 的 Ith 变红。同时可试改列名、隐藏或移动列、按工位筛选和下载当前筛选的模拟 CSV。

原型的字段、记录和合格明细定义在 HTML 内的 `fields`、`rows` 和 `sample`。增加试验字段时，为集合项保留测点身份。`appearance` 集中处理字体状态，`renderDetail` 展开该状态的依据。
