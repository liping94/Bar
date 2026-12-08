# IRVR 测试条件

在工位测试参数中，IRVR 排在 EA 后面。左侧定点列表用「全部 / Ir / Vr」按钮切换，右侧同时展开 Ir-LD、Vr-LD 扫描表单。页面宽度较小时，两组扫描跟在列表下方。每组扫描独立启用、编辑和校验。

| 类型 | 扫描和定点的设定量 | 测量量 |
| --- | --- | --- |
| Ir-LD | 电压（V） | 电流 |
| Vr-LD | 电流（μA） | 电压 |

扫描时序统一使用 μs。两组扫描的档位都来自工位设置中「LD 输出」指定的源表。启用扫描时，步进必须非零且方向与起止点一致。

定点表格以只读方式显示索引、名称、测量量和带单位的设定值。点击「添加点」打开新增弹窗。单击定点行的信息列，或在该单元格按 Enter，打开该定点的编辑弹窗。可修改测试类型、名称、设定值和索引。同一类型内的名称必须唯一。确认后更新列表，取消或按 Esc 放弃草稿。操作列按钮直接执行上移、下移或删除。

索引从 1 开始，对同一工位的全部定点连续编号。添加时默认排在末尾，也可以输入索引插入指定位置。编辑索引并保存后，该定点移到指定位置，其余定点顺延或前移。切换筛选时保留原索引。上移和下移交换当前可见的相邻点，隐藏点继续占用原有位置。删除后自动补齐索引。

配置跟随测试参数统一保存。复制测试型号时可单独选择 IRVR。页面绑定到 `IrVrConditionViewModel`，定点索引由 `IrVrCondition.Points` 的集合顺序生成。弹窗由 `IrVrPointEditorDialogViewModel` 保存并校验草稿，确认时由页面 ViewModel 提交到当前工位。两组扫描复用 `Resources/Templates/IrVrCondition.xaml` 中同一份表单模板。数据模型在 `BarChip.Common/Models/Conditions/IrVrCondition.cs`，工位配置及其运行快照从 `StationTestSettings.IrVrCondition` 读取。扩展扫描字段时，在公共扫描模型和模板中同时维护，增加量程角色时同步更新源表档位同步与引用枚举。

当前 `IrVrAction` 仍生成演示曲线。连接真实源表执行扫描和定点测量时，从工位运行快照读取这份配置，并按当前仪器接口转换 V、μA 和 μs。

在 Action 内用 `data.Settings.IrVrCondition` 取得 `IrScan`、`VrScan` 及 `Points`。通过 `context.GetStationSettings<IStationHardwareBindings>().FindSource(StationSourceRole.LdOutput)` 读取源表绑定与通道。曲线配置与测试条件分开保存，内置 IRVR 演示用 `reverseCurrent` 上报 V 与 μA 曲线。读取设备、提交曲线和保存图片见[综合接入示例](../PROJECT_GUIDE.md#12-action-读取参数申请设备和保存图片)。
