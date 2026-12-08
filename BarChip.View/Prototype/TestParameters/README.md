# 测试参数布局原型

用 Chrome 或 Edge 打开 [index.html](index.html)。文件可离线运行，包含 10 个工位视图和公共参数。工位视图共用一条横向工位栏，每张卡片包含工位名、前缀和索引。公共参数页直接显示公共表单。工位参数分开保存，公共参数由各工位共享。点击「保存全部」或按 Ctrl+S 可在当前浏览器保留演示草稿。

## 布局

左侧用分割线区分公共参数和工位参数，当前页通过强调线、加粗和高亮显示。点任意工位菜单会直接打开上次选中的工位。条件组、计量指标类别和图表类型仍可切换。点击点位时，编辑面板在点位区右侧打开，测试条件原位保留。关闭编辑后恢复完整点位表。LIV 和 SOA 可从扫描设置打开预览。

常规桌面尺寸下，长列表在表格内滚动，表头固定。窗口很窄或高度不足时，工作区可局部滚动，工位和保存入口保持可见。

布局参考了 [NI TestStand 的序列编辑器](https://www.ni.com/en/shop/electronic-test-instrumentation/application-software-for-electronic-test-and-instrumentation-category/what-is-teststand.html)、[VS Code 的侧栏和中央工作区](https://code.visualstudio.com/docs/getstarted/userinterface)以及 [Visual Studio 的当前对象属性窗口](https://learn.microsoft.com/en-us/visualstudio/ide/reference/properties-window)。

| 视图 | 同屏内容 |
| --- | --- |
| LIV | 扫描范围、LD 时序、联动偏置、仪表档位、采样和计量点。 |
| 光谱 | 光谱仪参数、跨度和掩模等设置、加电时序、采样、测试点和波长差规则。 |
| 发散角 | 扫描角度、加电时序、光源与偏置、计算条件和角度预览。 |
| EA | 扫描、扫描时序、加电与采样、SOA 偏置和测点。 |
| SOA | 扫描、扫描时序、LD 电源和量程、EA 偏置、定点及计算条件。 |
| IRVR | Ir-LD 与 Vr-LD 两组扫描、各自的时序和量程、定点。 |
| 温度 | 温控模式、目标温度与容差、颜色和首页预览。 |
| 合格条件 | 参与判定的计量指标和条件表。 |
| 参数分档 | 当前指标的十档范围和前置条件。 |
| 曲线坐标 | X/Y 轴、图表显示、来源、工位叠加、曲线系列和示例曲线。 |
| 公共参数 | Chip 与 Bar 规格、定位与打点、电压与 LIV 检查。 |

## 维护

`views` 分派各视图，`showStations` 集中管理工位栏。`parameterGrid` 组织固定参数区，`dataGrid` 组织可独立滚动的数据区，`pointWorkspace` 为点位表提供编辑面板。`seedStation` 提供演示数据，`control` 统一绑定字段和单位。业务字段与导航参照 `Views/TestSettingView.xaml`、`Views/ConditionBaseView.xaml` 和各参数视图。

当前原型用于验证布局和操作。曲线、量程及计量指标选项使用演示数据。正式移植时复用项目已有 XAML 资源、ViewModel、设备绑定、权限和保存入口。
