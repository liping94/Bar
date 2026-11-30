# BarChip.Language

面向 `net6.0-windows` 的语言资源模块。`Languages/zh-CN.xaml`、`Languages/en-US.xaml` 保存同一套资源键，`LangService` 负责加载、切换及读取资源。

页面固定文案使用 `DynamicResource`。`SwitchLang` 会替换字典并发送语言通知。语言菜单显示语言本名“简体中文”和“English”。

主窗口的语言菜单通过 `LanguagePreferenceService` 使用 `LocalStorage` 写入独立文件 `%LOCALAPPDATA%\Pss\Storage\Language`，内容为 JSON 字符串 `"zh-CN"` 或 `"en-US"`。应用启动时在创建登录窗口和主窗口前恢复选择。文件缺失、格式无效或语言代码无效时，按系统界面语言选择，中文区域使用 `zh-CN`，其余区域使用 `en-US`。保存失败时仍应用本次选择，并在主窗口提示。数值解析和保存继续使用原有的 `CurrentCulture`。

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

增加支持的界面语言时，同时更新 `LanguageConst` 的菜单选项和 `LangService` 的语言资源加载规则。偏好文件以语言代码为准，菜单显示名可独立调整。

新增文案必须同时更新两套字典，保证键及格式占位符一致。优先复用已有键，新增键使用能表达业务用途的名称。不要翻译内部枚举、筛选标识、设备命令、文件扩展名或导出路径。

新增 CSV 字段时，`CsvTemplateField.Name` 和 `DisplayName` 可以使用资源键。判定指标和模板绑定持久化的是业务 ID，语言字典只提供显示文案。可对照[LIV 条件字段示例](../PROJECT_GUIDE.md#105-让设定值出现在模板配置)。

CSV 模板使用 `CsvUnifiedOutputMetrics`、`CsvExpandMetrics` / `CsvCollapseMetrics`、`CsvDragStation`、`CsvDragReportHint`、`CsvRenameHeader` 等资源描述统一指标、整组拖拽和表头改名；用户输入的公共名称和表头仍按原文保存。旧格式提示使用“当前版本”，不在资源中硬编码编辑定义版本号。

长文本规则由 Share 的 `TextLayout` 统一提供。文字必须处于有限宽度的 Grid 列或控件中，才能出现省略号；不要用横向 StackPanel 让整行按文本无限增长。完整内容通过 ToolTip 查看，必要的多行错误说明可以明确设置 `TextWrapping=Wrap`。

英文界面使用简短文案：按钮优先 1–2 个词，菜单、表头和字段省略所在页面已明确的对象，例如温度页使用 `Target temp.`，数据库页使用 `File path`，CSV 操作使用 `Refresh`、`Reset name/format`。优先使用完整短词；必要时统一采用 `Temp.`（温度）、`Cont.`（连续）、`Meas.`（测量）、`Min` / `Max`、`incl.`（含边界）、`rev.`（反向）、`opt.`（可选），源表脚本片段可使用通用术语 `SMU`。保留单位、有效范围、快捷键、格式占位符，以及确认和错误提示中的操作后果，不为缩短文字修改资源键、业务 ID 或用户内容。

文案长度应按实际字体和控件可用宽度复核，不能仅按字符数判断。重点检查测试条件的 88 像素标签列、温度页的 94 像素标签列、CSV 工具栏和权限设置。短操作仍放不下时，复用全局样式调整控件：测试操作统一使用 `OperationRunButton` 容纳完整的 `Resume` 等名称；源表档位行的移除使用“×”，保留本地化 ToolTip 和无障碍名称。修改资源后检查两套字典的键、格式占位符、单位和 `xml:space` 空白保持一致，再构建应用。

构建：`dotnet build BarChip.Language/BarChip.Language.csproj`。修改资源后，在开发环境中切换语言和主题，检查页面文案及配色。页面组织和资源加载见 [综合说明](../PROJECT_GUIDE.md)。
