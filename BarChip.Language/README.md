# BarChip.Language

面向 `net6.0-windows` 的语言资源模块。`Languages/zh-CN.xaml`、`Languages/en-US.xaml` 保存同一套资源键，`LangService` 负责按系统语言初始化、切换及读取资源。

页面固定文案优先使用语言资源键；动态绑定文字可以通过视图层的资源辅助行为显示。新增界面文案时同步维护中英文资源，保持键一致，避免在 ViewModel 中重复保存已经翻译的固定文案而无法实时更新。

构建：`dotnet build BarChip.Language/BarChip.Language.csproj`。实际语言和主题联动在 `BarChip.View.Tests` 验证。页面组织和资源加载见 [综合说明](../PROJECT_GUIDE.md)。
