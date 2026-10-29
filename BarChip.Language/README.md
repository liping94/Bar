# BarChip.Language

面向 `net6.0-windows` 的语言资源模块。`Languages/zh-CN.xaml`、`Languages/en-US.xaml` 保存同一套资源键，`LangService` 负责按系统语言初始化、切换及读取资源。

页面固定文案使用 `DynamicResource`；`SwitchLang` 会即时替换字典并发送语言通知。系统中文区域回退到 `zh-CN`，其余区域回退到 `en-US`，不修改数值解析和保存使用的 `CurrentCulture`。语言菜单显示语言本名“简体中文”和“English”。

## 界面接入

```xml
xmlns:loc="clr-namespace:BarChip.Language;assembly=BarChip.Language"

<TextBlock
    Text="{DynamicResource UiSaveAndSwitch}"
    Style="{StaticResource TextLayout}" />
<TextBlock
    Text="{loc:Format Key=Ui0Selected, Value={Binding SelectedCount}}"
    Style="{StaticResource TextLayout}" />
<TextBlock
    Text="{loc:Display Value={Binding FixedOption}}"
    Style="{StaticResource TextLayout}" />
```

`Format` 将单个绑定值填入资源的 `{0}`，同时监听语言切换。代码中的动态提示使用 `LangService.Instance.GetValue(key)` 或 `Format(key, args)`，不要拼接依赖中文词序的句子。

只读计算属性继承 `BarChip.Share.Localization.LocalizedBindableBase`，并标注 `[LocalizedProperty]`。切换语言只通知这些显示属性；不要标记可编辑字段，也不要发布全属性变更，否则可能误触发保存状态。验证模型可继承 `LocalizedObservableValidator`，切换时仅重新计算已有验证错误。属性目录标题使用 `[LocalizedDisplayName(key)]`。

固定选项、菜单键和库元数据可使用 `Display` 或 `TranslateDisplay`，显示值变化不会替换 `SelectedItem` 和稳定 ID。指标目录的“点位 · 指标 / 单位”使用 `Display Metric=True`，保留用户点位名和单位。用户输入、型号名称、设备名称、脚本文本和自定义 CSV 表头不能交给通用翻译方法。

底层业务库不必引用 WPF。其已收录的固定错误在显示边界使用 `Display Messages=True` / `TranslateMessage`：匹配完整资源模板并保留参数原文，不做子串替换。未收录的设备或第三方异常原样显示；新增可预期提示应补齐中英文资源，优先直接按键生成消息。该方法不用于协议、持久化数据或任意用户内容。

## 扩展与检查

新增文案必须同时更新两套字典，保证键及格式占位符一致。优先复用已有键，新增键使用能表达业务用途的名称。不要翻译内部枚举、筛选标识、设备命令、文件扩展名或导出路径。

长文本规则由 Share 的 `TextLayout` 统一提供。文字必须处于有限宽度的 Grid 列或控件中，才能出现省略号；不要用横向 StackPanel 让整行按文本无限增长。完整内容通过 ToolTip 查看，必要的多行错误说明可以明确设置 `TextWrapping=Wrap`。

构建：`dotnet build BarChip.Language/BarChip.Language.csproj`。修改资源后，在开发环境中切换语言和主题，检查页面文案及配色。页面组织和资源加载见 [综合说明](../PROJECT_GUIDE.md)。
