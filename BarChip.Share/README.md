# BarChip.Share

面向 `net6.0-windows` 的共享 WPF 资源与控件。提供深浅主题、语义画刷、窗口与基础控件样式、矢量图标、资源查找和对话框辅助功能。

`Resources.xaml` 为共享入口，`Styles/Controls.xaml` 组合基础控件资源，`Themes` 保存两套同名调色板，`Styles/Setting.xaml` 将颜色映射为语义画刷。业务专用样式和模板位于 `BarChip.View/Resources`。

颜色和图标通过 `DynamicResource` 响应主题切换；不要在局部样式重新合并固定主题以遮蔽当前资源。尺寸、模板继承和转换器等不随主题变化的资源可以静态引用。

详见 [主题颜色说明](../主题颜色使用说明.md)、[资源组织](../BarChip.View/Resources/README.md) 和 [综合说明](../PROJECT_GUIDE.md)。构建：`dotnet build BarChip.Share/BarChip.Share.csproj`；实际控件回归：`dotnet run --project BarChip.View.Tests -- --filter TestShared`。
