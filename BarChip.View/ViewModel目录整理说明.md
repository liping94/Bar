# ViewModel 目录职责与维护

## 整理依据

整理前，`ViewModels` 的 62 个 C# 文件混合了 120 处顶层类型声明（包含 partial 声明），其中 55 个类型没有 `ViewModel` 后缀。逐项检查后，28 个类型实际负责输入草稿、属性通知、校验、交互或子视图组合，保留为 ViewModel 并规范命名；其余 27 个类型移到各自职责目录。

判断职责时看类型承担的行为。只读行如果组织图表实例、子 ViewModel 或结果展示状态，也属于 ViewModel；下拉选项、预览数据、枚举、校验规则和集合工具则分别归类。不能仅根据是否继承 `BindableBase` 判断，也不要为了整理目录给纯数据类型补上通知基类。

原来的 `OperationItems.cs`、`CalibrationEditors.cs`、`PlotTypeEditors.cs`、`CsvTemplatePresentation.cs` 等聚合文件已经拆开。页面的 `.Run.cs`、`.Charts.cs`、`.Native.cs` 等 partial 文件继续保留，只描述对应页面自身的职责；私有检查点、比较器和运行回调等实现细节仍封装在所属类型内。

## 目录与类型去向

| 目录 | 职责及代表类型 |
| --- | --- |
| `ViewModels` 根目录 | 页面、对话框和现有共享交互入口，保留 Prism 导航约定 |
| `ViewModels/Calibration` | 校准数值、测量行、波长和工位草稿，以及温度校准编辑器 |
| `ViewModels/Csv` | CSV 勾选、来源选择、预览列和分组的可绑定编辑状态 |
| `ViewModels/Database` | `DatabaseParameterViewModel`、`RequiredDatabaseParameterViewModel` |
| `ViewModels/Evaluation` | 合格规则、分档节点、区间和规则编辑器；避免 `Classification` 子命名空间与配置类型同名 |
| `ViewModels/Flow` | 流程节点、端口、连线、动作库、参数及试运行日志和步骤 |
| `ViewModels/Operation` | 工位、Bar、芯片、测试阶段、图表行、结果行和分档结果展示 |
| `ViewModels/Plots` | 图表类型、轴、Series、属性校验和 Action 关联编辑器 |
| `ViewModels/TestModels` | 型号列表行和模块复制勾选项 |
| `Models/Accounts` | 账号及角色说明选项 `AccountOption` |
| `Models/Csv` | CSV 预览行、标记、说明行定位、属性选项及公共字段记录 |
| `Models/Database` | 数据库类型选项、新建结果和参数选项 |
| `Models/Operation` | 结果列配置、运行日志、料盒方向和起始角选项 |
| `Models/Plots` | 通用图表选项 `PlotChoice<T>` |
| `Models/TestModels` | 只读模块保存状态和详情分组 |
| `Enums` | `CalibrationRange`、`FlowEditorTool`、`OperationState`、`MagazineSelectionMode`、`StationTemperatureState` |
| `Validation` | 数据库字段格式规则、数据库和型号表单的数据注解提示 |
| `Utils` | `OperationCollection<T>`，批量替换时集中发布集合通知 |
| `Uc` | `MagazineSelection` 与生成该命令参数的 `MagazineSelectionBehavior` |

例如，`CalibrationStationEditor` 改为 `CalibrationStationEditorViewModel`，`PlotTypeEditor` 改为 `PlotTypeEditorViewModel`，`GradeResultPresentation` 改为 `GradeResultViewModel`。`HardwareCreationInfo` 实际维护可编辑字段、型号选择和联动通知，因此改为独立的 `HardwareCreationViewModel`，继续承担硬件对话框的编辑状态。

`OperationChartRowViewModel` 和 `CalibrationMeasurementViewModel` 组合子 ViewModel；`OperationResultRowViewModel` 组织单颗 Chip 的结果快照、判定 / 分档格式及实际指标列，保留在界面状态层，不再持有料盒 ViewModel、图表实例或原始曲线。结果表的选择与筛选不驱动图表刷新，已移除历史查询页面及其 ViewModel。`OperationResultScopeOption` 提供测试记录工位及列设置范围的可绑定选项，纯日志 `OperationLog` 位于 `Models`。这些目录都属于 `BarChip.View`，可供业务层复用的测量和判定实体继续由 `BarChip.Common` 等原有项目维护。

## 校验边界

`Validation/DatabaseValidationRules` 只校验连接字符串和超时格式，不引用具体 ViewModel。名称查重依赖当前对话框持有的名称集合，放在 `DatabaseConnectionDialogViewModel.UniqueName`，通过该类型上的 `[CustomValidation]` 调用。必填和长度约束继续保留在绑定属性上。

`DatabaseValidationMessages` 与 `TestModelValidationMessages` 是 DataAnnotations 的资源入口，依赖现有语言服务；移动位置不会改变资源键、显示文案和字段错误模板。WPF 自身的 `Validation` 类型在有歧义时使用完整命名空间。

## 后续维护

1. 新建类型先按职责选择目录，一个顶层类型对应一个文件，文件名与类型名一致；页面 partial 文件保留页面名和职责后缀。
2. 新增子 ViewModel 使用 `ViewModel` 后缀，命名空间与功能子目录一致。先复用现有分组，功能确实独立时再增加分组。
3. 纯选项和只读记录放在对应 `Models` 子目录，状态枚举放在 `Enums`。校验、集合通知和配置存储分别归 `Validation`、`Utils`、`Services`，不塞入 ViewModel 聚合文件。
4. 移动类型时同步修改 C# 引用、XAML 的 `x:Type`、`x:Static`、`d:DataContext` 和容器注册。页面名称及导航注册仍沿用现有约定。
5. 本地化属性、命令、草稿检查点和订阅释放属于交互行为，移动文件时保留其实现；配置的 JSON 结构不因界面类型整理而改变。
6. 构建 `BarChip.sln` 检查跨项目引用和 WPF 标记编译；需要额外回归时使用仓库外临时方案，验证后删除，不新增测试项目。

## 本次验证

- `dotnet build BarChip.sln --no-restore -t:Rebuild` 完整重建通过，0 个错误；依赖包兼容性和现有可空性警告仍由原项目维护。
- 使用仓库外的 Roslyn 脚本比对原有 120 处类型声明的语法标记，除类型命名和明确迁移的名称查重入口外，实现保持一致；查重方法迁移前后的实现也单独比对通过。
- 检查当前 93 个 ViewModel 文件，每个文件只含对应的顶层 ViewModel 声明，命名空间与目录一致；4 个受影响的 XAML 文件在还原类型映射后结构一致。
- 临时脚本与快照在验证后删除，没有新增测试项目。
