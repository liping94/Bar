# 测试参数界面 WPF 落地

> 早期界面验收记录。当前工位条件和业务模型见[运行参数接入](../BarChip.Flow/运行参数接入说明.md)，具体页面和维护入口见 [View 专题索引](../BarChip.View/README.md#专题文档与验证)。

本次实现位于 `BarChip.View`，HTML 原型作为参考保留。

- 顶部集中放置页面标题、修改状态和保存操作；左侧为公共参数、搜索和工位列表，右侧顶部展示工位信息及实际绑定设备状态。
- 工位和条件页签继续使用项目的 `SelectionBrush / SelectionTextBrush` 实心选中效果。新增输入沿用工位编辑弹窗的填充色焦点反馈，没有增加选中描边。
- LD 模块为 560px 宽的紧凑双列，保留八个字段，参数示意图默认折叠。输入绑定到当前工位已有的 `LivCondition`，使用原有保存入口持久化；没有接入硬件扫描算法。
- 计量点保留原 420×320 卡片、分组编辑和算法控件。为 Iop / PoBpo 补充了遗漏的现有 `IthMeteringView` 模板映射，未另写计算或编辑逻辑。
- 光谱及流程保持现有控件与业务实现；公共参数和原有空白页继续留白。
- 颜色使用项目动态主题资源，支持已打开页面切换深浅主题。

## 温度条件

“温度条件”页签使用当前工位的 `StationCondition.TemperatureCondition`，包括：

- `Mode`：`Controlled`（控温）/ `Uncontrolled`（不控温）。不控温时禁用温度与误差输入，保留已有数值，显示颜色仍可编辑。
- `TargetTemperature`、`LowerTolerance`、`UpperTolerance`：单位 ℃，允许负温度和非对称误差。允许温度范围为目标温度加上下限偏差。
- `DisplayColor`：不透明 `#RRGGBB` 字符串，用于首页工位卡片的实际温度文字。选色支持实时预览、确认及取消；切换工位、离开页面时关闭选色，避免写错工位。

新增及旧文件缺失温度配置时，默认控温、目标 25 ℃、误差 −1 ～ 1 ℃、颜色 `#65D9AC`。温度参数通过已有“保存全部”持久化，型号复制中提供独立的“温度条件”选项，并自动包含工位结构。

控温时空值、非有限数字、反向误差区间及溢出的温度范围会阻止保存；不控温时跳过数值校验。颜色无论哪种模式都需要有效。无效输入不回写为上次有效数字，以免误保存。旧文件没有温度配置或其值为 null 时会补齐默认对象，不改写其它条件。

参数页的 25.0 ℃ 仅为颜色预览示例，不是实际温度。

首页卡片按 `station-temperature-card.html` 的 188×92 布局实现：顶部保留工位名称、运行状态及曲线对比，温度行显示实测值、目标与温度状态，底部保留 Bar/Chip 和任务进度。待机时任务行隐藏并保留位置，读数缺失时仅显示 `--.- °C`，隐藏状态文字和图标；卡片不判断或展示设备连接状态。有读数时，范围含上下限；低于下限显示“未达温”，超过上限显示“超出上限”，不控温时仍显示实测值。修改同工位温度配置会更新卡片，温度状态不改变生产运行状态。

实测数据入口为 `OperationViewModel.UpdateStationTemperature(stationId, temperature)`，单位摄氏度，可在采集线程调用。有有效温度就显示；没有有效读数时传 `null`，非有限值同样清空旧读数。该入口只更新当前型号内匹配的工位，数据不写入参数文件，也不接收设备连接状态。未提交读数前显示占位值，不使用目标温度、示例值或曲线数据替代实测值。

温度文字沿用配置色；在深浅主题或选中底色下对比度低于 4.5:1 时，仅调整显示明度，不修改保存的颜色。温度状态使用单独的文字、图标和主题语义色。

`TestStationTemperatureReadings` 和 `TestStationTemperatureCards` 覆盖实测值隔离、线程更新、闭区间判断、配置替换及解绑、真实卡片尺寸、对比操作、深浅主题对比度与多窗口尺寸。运行 `BarChip.View.Tests.dll --filter StationTemperature`；`BAR_FLOW_PREVIEW_DIR` 可输出真实首页及卡片截图。

`TestTemperatureConfiguration`、`TestTemperatureModelCopy`、`TestTemperatureView` 和 `TestTemperatureNavigation` 覆盖持久化、校验、旧文件、复制、真实控件/页签、选色生命周期、工位隔离及深浅主题。运行 `BarChip.View.Tests.dll --filter TestTemperature`；设置 `BAR_FLOW_PREVIEW_DIR` 可输出温度页的深浅主题截图。

温度实现验证：以上 4 项通过，另有工位导航、型号持久化/弹窗/切换及流程快照共 5 项通过，主程序独立目录编译通过。`TestParameterWorkspace` 在已有计量卡片高度断言处失败：当前 `MeteringConditionView` 使用 `Height="Auto"`，该测试仍要求固定 320px；本次没有调整计量卡片或这个断言。

## 验证

`TestParameterWorkspace` 使用实际 WPF、Prism 导航和临时配置文件，验证紧凑布局、工位搜索与数据隔离、模式切换、预览、保存恢复、选中/焦点效果、深浅主题及公共参数留白。截图覆盖 1920×1080、1366×768、1200×800 和长工位名，位于 `docs/previews/test-parameters/`。

```powershell
dotnet build BarChip.View.Tests/BarChip.View.Tests.csproj --no-restore
$env:BAR_PARAMETER_PREVIEW_DIR = 'D:\git\Bar\docs\previews\test-parameters'
dotnet BarChip.View.Tests/bin/Debug/net6.0-windows/BarChip.View.Tests.dll --filter ParameterWorkspace
```

全量回归为 37/41。布局、选中状态、工位导航、设备摘要、保存恢复和流程测试通过；四项原有计量/光谱测试仍失败，详见 `docs/previews/test-parameters/regression.log`：

- `TestComposition`：配置存在相同参数类型时的复用行为与测试期望不一致。
- `TestInvalidConfiguration`：当前配置查找实现没有抛出测试预期的重复配置异常。
- `TestSpectralConditions`、`TestSpectralViewBindings`：当前光谱模型的标题/类型初始化与测试期望不一致。

这些业务实现不在本次界面调整中改写。测试初始化改为只加载一次公共主题字典，避免重复加载造成主题检查失真。

主程序默认输出文件被正在运行的 `BarChip.App` 和 Visual Studio 占用。独立目录编译通过：

```powershell
dotnet build BarChip.App/BarChip.App.csproj --no-restore -p:OutDir=D:/git/Bar/BarChip.App/bin/ParameterPreview/
```

现有实例不会自动更新；停止调试后正常重新编译运行即可查看新版。构建保留仓库现有的 net6.0 依赖兼容性及可空性警告。
