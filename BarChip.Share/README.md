# BarChip.Share

面向 `net6.0-windows` 的共享 WPF 资源与控件。提供深浅主题、语义画刷、窗口与基础控件样式、矢量图标、资源查找和对话框辅助功能。

`Resources.xaml` 为共享入口，`Styles/Controls.xaml` 组合基础控件资源，`Themes` 保存两套同名调色板，`Styles/Setting.xaml` 将颜色映射为语义画刷。业务专用样式和模板位于 `BarChip.View/Resources`。

颜色和图标通过 `DynamicResource` 响应主题切换；不要在局部样式重新合并固定主题以遮蔽当前资源。尺寸、模板继承和转换器等不随主题变化的资源可以静态引用。

`Styles/Typography.xaml` 的 `TextLayout` 统一设置单行、省略号和全文 ToolTip，不强制前景色，保证按钮选中态与主题颜色正常继承。`TextPrimary`、`TextBody` 和 `TextEllipsis` 在此基础上添加语义颜色与对齐。字符串内容模板覆盖按钮、页签、表头等默认文本；固定选项使用 `LocalizedOptionTemplate` 等模板，以显示翻译而不修改绑定值。

长文本布局必须给内容有限的可用宽度：工具栏按钮、页签设置最大宽度，图标与文本使用 `Auto` / `*` 两列 Grid。不要依靠水平 StackPanel 的无限测量来排布长标题。业务独立资源字典需要显式合并 Typography 后再继承 `TextLayout`；需要换行的说明和验证错误可在局部覆盖 `TextWrapping`。

`Localization` 提供语言切换时只刷新标记属性的基类，具体接入和资源维护见 [国际化说明](../BarChip.Language/README.md)。

`Uc/GrowlHost.cs` 集中定义 `HomePage` Token。主窗口和登录窗口的提示面板使用 `GrowlHost.IsEnabled=True`，随 Loaded / Unloaded 注册和注销，避免隐藏窗口或旧窗口抢占消息。业务页不再注册其它 Growl Token；异步确认通过当前宿主识别新增实例，离页取消只清理该提示。主窗口宿主放在 `DialogContainer` 外层，保持弹窗期间的显示与交互。

`Styles/Validation.xaml` 提供共享必填标记 `RequiredFieldMark` 和控件下方的 `InlineValidationErrorTemplate`。绑定使用 `ObservableValidator`、`[Required]` / `[CustomValidation]` 和 `ValidatesOnNotifyDataErrors=True`。输入控件放在 `AdornerDecorator` 中，随后放置 `DataContext` 指向该控件的 `InlineValidationSpacer` 文本块；占位文本不可见，但会为错误换行预留真实高度。承载整个字段对象的 Content 绑定应关闭验证，避免默认红框重复显示。完整使用示例见 [数据库配置说明](../BarChip.View/数据库配置说明.md)。

详见 [主题颜色说明](../主题颜色使用说明.md)、[资源组织](../BarChip.View/Resources/README.md) 和 [综合说明](../PROJECT_GUIDE.md)。构建：`dotnet build BarChip.Share/BarChip.Share.csproj`；控件修改后在开发环境中检查深浅主题与交互状态。
