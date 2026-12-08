# BarChip.Share

面向 `net6.0-windows` 的共享 WPF 资源与控件。提供明暗主题和彩色调色板、语义画刷、窗口与基础控件样式、矢量图标、资源查找和对话框辅助功能。

`Resources.xaml` 为共享入口，`Styles/Controls.xaml` 组合基础控件资源，`Themes` 保存共享同一组资源键的调色板，`Styles/Setting.xaml` 将颜色映射为语义画刷。业务专用样式和模板位于 `BarChip.View/Resources`。

流程 Action 的图标源由 Flow 的 `FlowActionIcon` 提供。设备、通知和常用交互等跨页面图标放在 `DrawingImages.xaml`。View 负责将动作图标转换成 WPF 元素。

颜色和图标通过 `DynamicResource` 响应主题切换；不要在局部样式重新合并固定主题以遮蔽当前资源。尺寸、模板继承和转换器等不随主题变化的资源可以静态引用。

屏幕取色统一使用 `ScreenColorPicker`，覆盖原调色板外框和分隔线。承载调色板的外层使用或继承 `ScreenColorPickerSurface`，把附加属性 `ScreenColorPicker.HideWhileSampling` 绑定到取色控件的 `IsSampling`。取色时整个外层立即隐藏，左键应用采样色，按 Esc 或右键取消。业务页面沿用各自的 `SelectedBrush` 绑定和确认、取消入口。

列表空态复用 `DrawingImages.xaml` 的 `EmptyListDrawing` 和 `Styles/Controls.xaml` 的 `EmptyListIllustration`。默认 `DataGrid` 样式通过 `ListEmptyState.Show` 按 `HasItems` 显示插图，保留表头和滚动区。数据列表可主动设置 `ListEmptyState.Show="True"`。如需按加载状态控制显隐或将清除筛选按钮与插图一起排版，页面可把共享 `Image` 样式绑定到现有的状态，并在表格上关闭自动空态。嵌在表单中的短表格可使用 `CompactDataListHeight`，主表格继续填充可用空间。

`Styles/Typography.xaml` 的 `TextLayout` 统一设置单行和省略号，不自动生成 ToolTip，也不强制前景色，保证按钮选中态与主题颜色正常继承。`TextPrimary`、`TextBody` 和 `TextEllipsis` 在此基础上添加语义颜色与对齐。字符串内容模板覆盖按钮、页签、表头等默认文本；固定选项使用 `LocalizedOptionTemplate` 等模板，以显示翻译而不修改绑定值。

`Behaviors/ToolTipPolicy.Initialize()` 在应用构造时注册一次，统一取消空字符串、纯空白和与控件正文相同的提示。组合详情等 Popup 接好数据上下文后检查，空内容在绘制前关闭；显式内容模板保留其自身呈现逻辑。业务页面仅为图标含义、错误原因及补充详情显式提供 ToolTip，不为普通标签、按钮文字或数据名称重复提供提示。新增提示需检查绑定为空时的表现，不能依赖全局文字样式补齐。

普通 ToolTip 统一使用 `Styles/Controls.xaml` 的共享样式。模板通过 `ToolTipBorderThickness` 读取调色板中的描边厚度。深色及霓虹夜航为 `0`，其余主题为 `1`。调整全局提示框描边时，修改对应主题中的这个资源键。

长文本布局必须给内容有限的可用宽度：工具栏按钮、页签设置最大宽度，图标与文本使用 `Auto` / `*` 两列 Grid。不要依靠水平 StackPanel 的无限测量来排布长标题。业务独立资源字典需要显式合并 Typography 后再继承 `TextLayout`；需要换行的说明和验证错误可在局部覆盖 `TextWrapping`。

`Localization` 提供语言切换时只刷新标记属性的基类，具体接入和资源维护见 [国际化说明](../BarChip.Language/README.md)。

`Uc/GrowlHost.cs` 集中定义 `HomePage` Token，`Services/INotificationService.cs` 与 `Services/GrowlNotificationService.cs` 封装所有 `Info`/`Success`/`Warning`/`Error`/`Confirm`/`ConfirmAsync` 调用并固定投递到 `HomePage` 宿主。主窗口和登录窗口的提示面板使用 `GrowlHost.IsEnabled=True`，随 Loaded / Unloaded 注册和注销，避免隐藏窗口或旧窗口抢占消息。异步确认通过当前宿主识别新增实例，离页取消只清理该提示。主窗口在 `DialogContainer` 上设置 `hc:Dialog.Token="HomePage"`，将弹窗遮罩和背景禁用状态限制在该容器内。Growl 面板作为容器上方的同级元素，弹窗打开时仍可显示和接收点击。

Growl 默认使用 HandyControl 主题提供的样式。`Styles/Growl.xaml` 保留自定义模板，样式键为 `CustomGrowlStyle`。需要使用该模板时，可合并此字典并显式应用该样式键。

`Styles/Validation.xaml` 提供共享必填标记 `RequiredFieldMark` 和控件下方的 `InlineValidationErrorTemplate`。绑定使用 `ObservableValidator`、`[Required]` / `[CustomValidation]` 和 `ValidatesOnNotifyDataErrors=True`。输入控件放在 `AdornerDecorator` 中，随后放置 `DataContext` 指向该控件的 `InlineValidationSpacer` 文本块；占位文本不可见，但会为错误换行预留真实高度。承载整个字段对象的 Content 绑定应关闭验证，避免默认红框重复显示。完整使用示例见 [数据库配置说明](../BarChip.View/数据库配置说明.md)。

详见 [主题颜色说明](../主题颜色使用说明.md)、[资源组织](../BarChip.View/Resources/README.md) 和 [综合说明](../PROJECT_GUIDE.md)。执行 `dotnet build BarChip.Share/BarChip.Share.csproj` 构建，控件修改后在开发环境中检查各主题与交互状态。
