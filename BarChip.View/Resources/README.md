# WPF 资源组织

应用和设计器统一引用 `BarChip.View/Resources/Resources.xaml`。样式在应用级加载；页面使用 `StaticResource` 引用，主题颜色继续使用 `DynamicResource`。

历史时间显示复用该入口登记的 `LocalTimeConverter`：存储采用 UTC，界面转换为本地时间，不改写持久化值。

| 位置 | 职责 |
| --- | --- |
| `BarChip.Share/Styles` | 公共控件模板、输入控件、按钮、复选框、文字角色及默认样式 |
| `BarChip.View/Resources/Styles` | 按账号、导航、参数、设备、条件、曲线、CSV、操作、流程和弹窗分组的具名业务样式 |
| `BarChip.PermissionControl/Resources/Styles` | 权限模块的具名样式 |
| `Resources/Templates` | 可复用的数据模板、设备图形和相关资源 |
| `Resources/Scopes` | 将全局具名样式映射到特定区域的隐式控件类型，仅包含引用和 `BasedOn` 映射 |

`Views` 和 `Uc` 下的页面不定义 Style，也不存放独立资源字典。页面保留布局、绑定、事件，以及确实依赖该页面事件或名称作用域的数据模板。

无障碍名称优先使用控件自身的文字。输入框或列表已有可见标签时，使用 `AutomationProperties.LabeledBy` 引用它。图标或符号按钮、共用标题下需要分别识别的日期输入框，按需设置 `AutomationProperties.Name`。

普通按钮复用 `ButtonSecondary`，主按钮复用 `ButtonAccent`；文字复用 `TextPrimary`、`TextBody`、`TextEllipsis`。所有复选框继承 `CheckBoxDefault`，业务变体只调整尺寸和间距，不复制模板。只有 `IsChecked` 控制勾选填色；鼠标点击不会留下焦点文字色或底色，Tab 键导航通过 `FocusVisualStyle` 显示独立提示。

测试参数页的条件分类和条件实例菜单共用 `Styles/Navigation.xaml` 中的 `ConditionTabItem`。选中项在左侧显示使用 `AccentTextBrush` 的圆角竖线，新增条件菜单项时沿用该样式。

字段验证复用 `BarChip.Share/Styles/Validation.xaml`：`RequiredFieldMark` 标记必填，`InlineValidationErrorTemplate` 在控件下方显示 `INotifyDataErrorInfo` 错误，`InlineValidationSpacer` 为错误提示预留固定槽位。绑定使用 `ObservableValidator`、`[Required]` / `[CustomValidation]` 和 `ValidatesOnNotifyDataErrors=True`。输入控件放在 `AdornerDecorator` 中，随后放置 `DataContext` 指向该控件的 `InlineValidationSpacer` 文本块；占位符保持固定高度，错误通过 Adorner 显示，不参与字段行的换行测量。普通 ViewModel 字段错误使用 `InlineValidationSlot`：空提示设为 Hidden，提示单行省略，完整内容可通过悬浮提示查看，避免提示显隐改变表单或表格行的位置。数据库页面已接入文本框、下拉框、密码控件和类型选择列表；不要另加页面级红框或用总错误标签代替字段原因。

`Scopes` 不定义新的控件外观。不同区域确实需要不同默认尺寸、行样式或弹出层样式时，在这里选择现有全局样式，避免把某个业务页面的隐式样式应用到全程序。局部作用域和数据模板只引用已加载的全局资源，不能再次合并整个基础控件或业务样式目录，否则会覆盖父区域的隐式样式，改变嵌套控件的尺寸及布局。

跨字典的 `StaticResource` / `BasedOn` 依赖必须显式合并。使用 `BarChip.Share.Resources.SharedResourceDictionary` 和完整的 `/程序集;component/Resources/...` 路径，按 UI Dispatcher 共享同一个字典实例，避免每个业务字典复制调色板和基础样式。依赖必须保持无环。

`BarChip.Share/Styles/Controls.xaml` 统一组合控件库、主题和基础样式；`ThemeService` 在该实例中更新皮肤、调色板、画刷和图标。不要在业务字典中直接加载固定的 `Dark.xaml`、`Light.xaml` 或 `Setting.xaml`。

新增样式优先继承已有资源，把新定义加入相应业务目录。流程编辑器的拖拽事件保留在页面控件上，不放进资源字典的 `EventSetter`。

工位配置的设备分类、表头和设备行尺寸在 `Templates/StationInlineEditor.xaml` 中维护。设备行复用 `DeviceKindIcon` 和 `DeviceVisuals.xaml` 中的型号、端点图标，使用主题画刷突出设备图标与流程标识。型号和端点为空时隐藏对应的图标和文字。表头与设备行共用 `StationDeviceActionsWidth`，调整 `Styles/StationDeviceActions.xaml` 中的行内按钮尺寸时应一起检查操作列宽度。

样式修改后构建应用，在开发环境中打开相关页面，检查资源加载及深浅主题下复选框的勾选、取消、悬停、焦点、三态和禁用状态。

生产页芯片条的具名样式位于 `Styles/OperationChips.xaml`，由全局 `Styles.xaml` 加载。`Uc/OperationChipStrip` 按完整可用宽度计算分页容量，单行 `UniformGrid` 在按钮宽度限制内等分当前组，并靠左排列。调整按钮外边距时，同步更新控件中的槽宽。Chip 按钮背景绑定共享未测、NG、Pass 配色，文字自动对比；悬停使用半透明叠层，选中使用底部标记，均不能覆盖结果色。料盒单元复用 `Styles/Operation.xaml` 中的选中及悬停底色，指定范围的错误提示使用 `OperationSlotSelectionErrorStyle` 显示在字段旁。

料盒模式复用 `OperationMagazineMode`，继承 HandyControl 的 `RadioButtonSameAsButtonBaseStyle` 交互状态，替换其自带的粗选中描边模板，使用主题底色呈现“全部 / 指定 / 框选”分段按钮。三个按钮放在同一个父容器内自动互斥，不设置跨模板共享的 `GroupName`；模式与清空共用一行。“全部”同时承担全选，范围输入由 `OperationSpecifiedSlotInput` 仅在指定模式显示，输入后实时生效。文字和字符串模板不再自动生成 ToolTip；图标、错误及补充详情仍可显式提供，禁止重复标签正文。

Chip 配色设置支持“恢复默认”。默认未测项及其色块通过样式触发器使用 `ControlBrush` / `TextPrimaryBrush` 动态资源；自定义时才使用持久化的 RGB 配色。不能把恢复时读取的某个主题画刷永久缓存到按钮，否则切换主题后未测项不会更新。

生产页记录抽屉使用 `OperationDockOverlayStyle`、`OperationDockOverlaySpacerRowStyle` 和 `OperationDockResizeThumb`。记录高度只参与浮层内部布局，不能重新绑定到工作区图表行，也不能恢复 `GridSplitter.PreviousAndNext`。最大化只改变覆盖层跨度；浮层空白区域不设置透明背景，以便鼠标命中底下图表。

生产页记录与列设置弹窗共用 `OperationResultScopeButtons`。样式复用 `OperationMagazineMode` 的单选按钮外观，并通过 `ListSelection.ScrollIntoView` 定位已选项。两处 ViewModel 分别维护选中范围。

型号管理的具名样式位于 `Styles/TestModels.xaml`，只读摘要与复制选项位于 `Templates/TestModels.xaml`。折叠分组和创建方式选择器的 `ContentPresenter` 显式传递 `Foreground`，分组文字绑定 `TextPrimaryBrush`，避免深色主题出现黑字。工作台底部的短时成功提示复用 `Styles/Operation.xaml` 中的 `OperationToastSurface`，计时由 ViewModel 管理，不在样式中加入循环动画。


## 页面排版与设计时绑定

Views 下的 XAML 按元素和属性分行，并声明 d:DataContext、mc:Ignorable。设计时使用实际 ViewModel 类型与 IsDesignTimeCreatable=False，避免设计器执行依赖硬件或文件的业务构造函数；通用对话框宿主使用 Models/DialogHostDesignModel。资源字典负责样式预览，设计时数据上下文负责绑定类型提示。项目机制见 [综合技术说明](../../PROJECT_GUIDE.md)。

光谱页使用 `SpectralConditionViewModel` 提供设计时绑定类型。运行时，页面从该 ViewModel 的 `Parameters` 读取工位参数，从 `SpectralMetering` 加载测试点编辑器。

`Properties/DesignTimeResources.xaml` 为设计器加载共享样式和默认中文语言字典，运行时的语言切换仍由应用初始化负责。带权限的页面由 `PermissionGate` 统一识别设计模式，预览时不安装隐藏样式、不订阅登录会话。
