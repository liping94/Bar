# BarChip.Share

面向 `net6.0-windows` 的共享 WPF 资源与控件。提供深浅主题、语义画刷、窗口与基础控件样式、矢量图标、资源查找和对话框辅助功能。

`Resources.xaml` 为共享入口，`Styles/Controls.xaml` 组合基础控件资源，`Themes` 保存两套同名调色板，`Styles/Setting.xaml` 将颜色映射为语义画刷。业务专用样式和模板位于 `BarChip.View/Resources`。

颜色和图标通过 `DynamicResource` 响应主题切换；不要在局部样式重新合并固定主题以遮蔽当前资源。尺寸、模板继承和转换器等不随主题变化的资源可以静态引用。

`Styles/Validation.xaml` 提供共享必填标记 `RequiredFieldMark` 和控件下方的 `InlineValidationErrorTemplate`。绑定使用 `ObservableValidator`、`[Required]` / `[CustomValidation]` 和 `ValidatesOnNotifyDataErrors=True`。输入控件放在 `AdornerDecorator` 中，随后放置 `DataContext` 指向该控件的 `InlineValidationSpacer` 文本块；占位文本不可见，但会为错误换行预留真实高度。承载整个字段对象的 Content 绑定应关闭验证，避免默认红框重复显示。完整使用示例见 [数据库配置说明](../BarChip.View/数据库配置说明.md)。

详见 [主题颜色说明](../主题颜色使用说明.md)、[资源组织](../BarChip.View/Resources/README.md) 和 [综合说明](../PROJECT_GUIDE.md)。构建：`dotnet build BarChip.Share/BarChip.Share.csproj`；控件修改后在开发环境中检查深浅主题与交互状态。
