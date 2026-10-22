# 测试参数界面 WPF 落地

本次实现位于 `BarChip.View`，HTML 原型作为参考保留。

- 顶部集中放置页面标题、修改状态和保存操作；左侧为公共参数、搜索和工位列表，右侧顶部展示工位信息及实际绑定设备状态。
- 工位和条件页签继续使用项目的 `SelectionBrush / SelectionTextBrush` 实心选中效果。新增输入沿用工位编辑弹窗的填充色焦点反馈，没有增加选中描边。
- LD 模块为 560px 宽的紧凑双列，保留八个字段，参数示意图默认折叠。输入绑定到当前工位已有的 `LivCondition`，使用原有保存入口持久化；没有接入硬件扫描算法。
- 计量点保留原 420×320 卡片、分组编辑和算法控件。为 Iop / PoBpo 补充了遗漏的现有 `IthMeteringView` 模板映射，未另写计算或编辑逻辑。
- 光谱及流程保持现有控件与业务实现；公共参数和原有空白页继续留白。
- 颜色使用项目动态主题资源，支持已打开页面切换深浅主题。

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
