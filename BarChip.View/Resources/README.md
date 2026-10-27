# WPF 资源组织

应用和设计器统一引用 `BarChip.View/Resources/Resources.xaml`。样式在应用级加载；页面使用 `StaticResource` 引用，主题颜色继续使用 `DynamicResource`。

| 位置 | 职责 |
| --- | --- |
| `BarChip.Share/Styles` | 公共控件模板、输入控件、按钮、复选框、文字角色及默认样式 |
| `BarChip.View/Resources/Styles` | 按账号、导航、参数、设备、条件、曲线、CSV、操作、流程和弹窗分组的具名业务样式 |
| `BarChip.PermissionControl/Resources/Styles` | 权限模块的具名样式 |
| `Resources/Templates` | 可复用的数据模板、设备图形和相关资源 |
| `Resources/Scopes` | 将全局具名样式映射到特定区域的隐式控件类型，仅包含引用和 `BasedOn` 映射 |

`Views` 和 `Uc` 下的页面不定义 Style，也不存放独立资源字典。页面保留布局、绑定、事件，以及确实依赖该页面事件或名称作用域的数据模板。

普通按钮复用 `ButtonSecondary`，主按钮复用 `ButtonAccent`；文字复用 `TextPrimary`、`TextBody`、`TextEllipsis`。所有复选框继承 `CheckBoxDefault`，业务变体只调整尺寸和间距，不复制模板。只有 `IsChecked` 控制勾选填色；鼠标点击不会留下焦点文字色或底色，Tab 键导航通过 `FocusVisualStyle` 显示独立提示。

`Scopes` 不定义新的控件外观。不同区域确实需要不同默认尺寸、行样式或弹出层样式时，在这里选择现有全局样式，避免把某个业务页面的隐式样式应用到全程序。局部作用域和数据模板只引用已加载的全局资源，不能再次合并整个基础控件或业务样式目录，否则会覆盖父区域的隐式样式，改变嵌套控件的尺寸及布局。

跨字典的 `StaticResource` / `BasedOn` 依赖必须显式合并。使用 `BarChip.Share.Resources.SharedResourceDictionary` 和完整的 `/程序集;component/Resources/...` 路径，按 UI Dispatcher 共享同一个字典实例，避免每个业务字典复制调色板和基础样式。依赖必须保持无环。

`BarChip.Share/Styles/Controls.xaml` 统一组合控件库、主题和基础样式；`ThemeService` 在该实例中更新皮肤、调色板、画刷和图标。不要在业务字典中直接加载固定的 `Dark.xaml`、`Light.xaml` 或 `Setting.xaml`。

新增样式优先继承已有资源，把新定义加入相应业务目录。流程编辑器的拖拽事件保留在页面控件上，不放进资源字典的 `EventSetter`。

验证：`BarChip.View.Tests` 的 `--filter TestShared` 会加载并封存所有样式，检查延迟资源依赖，并在深浅主题中验证复选框保留焦点时的勾选、取消、悬停、三态和禁用状态。


## 页面排版与设计时绑定

Views 下的 XAML 按元素和属性分行，并声明 d:DataContext、mc:Ignorable。设计时使用实际 ViewModel 类型与 IsDesignTimeCreatable=False，避免设计器执行依赖硬件或文件的业务构造函数；通用对话框宿主使用 Models/DialogHostDesignModel。资源字典负责样式预览，设计时数据上下文负责绑定类型提示。项目机制见 [综合技术说明](../../PROJECT_GUIDE.md)。
