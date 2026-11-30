# Bar / Chip 测试工作台原型

双击 [index.html](index.html) 即可在浏览器离线打开。默认显示 Bar 条设备。通过「系统配置 → 设备形态 → Chip 设备 → 保存配置」切换，再查看「测试操作」。样例数据保存在本次页面会话，刷新恢复 Bar 条版。

主窗口菜单沿用 [HomePageView](../../Views/HomePageView.xaml) 和 [menus.json](../../Settings/menus.json) 的实际名称及顺序。「系统配置」沿用 [SystemSettingView](../../Views/SystemSettingView.xaml) 的主区页签布局，保留硬件配置、数据配置、数据存储及工厂模式四个页签，追加设备形态页签。硬件、数据页用只读样例展示现有的列表与详情布局，原型的操作范围是测试操作和设备形态。设备形态保存后直接进入测试操作，便于比较两个工作区。

## 交互

- 两版参照 [OperationView](../../Views/OperationView.xaml) 排布。顶部的统计、测试计划、测试模式、运行按钮及公共批次共用，工位条和工位／曲线对比在左侧，测试记录和日志从底部展开。
- **Bar 条版**使用右侧料盒和槽位选择，图表上方使用 Bar 编号与条内 Chip 序号。测试记录带有槽位和 Bar 字段。料盒「框选」在原型中演示点选。
- **Chip 版**在右侧录入扫码编号或手工编号并管理队列，图表上方显示当前真实 Chip 编号。测试记录按真实编号筛选，统计区显示今日完成 Chip 数和良率。
- 两版模拟三工位测试及开始、暂停、继续、停止，测试记录提供工位、Chip 和判定筛选。运行和暂停期间设备形态的保存入口锁定。Chip 队列按完成一颗移除一颗，停止后保留未完成的待测 Chip。

## WPF 实现建议

**一套程序，通过设备配置选择工作区。** 在部署或调试时写入设备级配置文件 `device.json`，例如 `{ "DeviceKind": "Chip" }`。选项为 `Bar` 或 `Chip`，与测试计划及现有的依次测试、独立测试分别配置。「系统配置 → 设备形态」可作为有权限用户的修改入口，保存后在下次启动装配对应工作区。

| 层次 | 落地方式 |
| --- | --- |
| 主窗口和导航 | 复用 `HomePageView` 和 `HomePageViewModel`。保留 `Test.Operation` 菜单和权限入口，由 Prism 根据设备配置装配现有 Bar 工作区或新增的 Chip 工作区。两个视图各自绑定对应 ViewModel，复用全局资源，补齐设计时 `d:DataContext`。通知仍通过 `HomePage` Token。 |
| 上料和定位 | Bar 上料入口把料盒槽位展开为有序 Chip 清单。直接测 Chip 的入口把扫码编号或设备提供的标识转换为同样的清单，单件定位会话通常只有一颗。设备如果有自动上料或不同定位方式，在这里适配。 |
| 执行及展示 | 把 `OperationViewModel.Run.cs` 中编排队列、建立轮次、运行和入库的生产逻辑提取为两个 ViewModel 共用的服务。沿用 `OperationExecutionService`、工位参数、测量 Action、合格判定、分档、曲线以及开始、暂停和停止的控制语义。各自检查上料和定位，并向执行器提交明确的待测清单。 |
| 追溯与导出 | 用通用测试轮次持有形态、待测 Chip 标识、工位和配置快照。Bar 模式保存 Bar 编号、槽位和条内序号，Chip 模式保存真实 Chip 编号。同步调整 `OperationRunData`、`BarTestRun`、`ChipTestSummary`、查询统计及 CSV 字段。 |

当前 `OperationExecutionService` 按 `ChipCount` 循环，每轮执行一次开始与结束节点。`ProductionRun.Create` 通过 Bar ID 和序号生成 Chip 标识，`OperationViewModel.Run.cs` 又按槽位送入任务。第一步应明确测试轮次的输入和 Chip 身份，保住开始、结束和 CSV 提交的语义。直接测 Chip 的首版可按一颗一个轮次解释，等实际设备的上料方式确定后，再决定是否需要同轮次多颗。

如果「Visual Studio 中的适配器」指配置管理器，VS 的生成配置负责构建方案。开发时可以给 Bar 与 Chip 准备两份运行配置，使用同一个程序验证。程序中的设备适配实现可在启动时通过依赖注入选择。

## 维护

样式、事件和演示曲线都在 HTML 内。设备切换由 `device` 表单提交，`renderBarFeed` 和 `renderChipFeed` 分别绘制右侧上料区，`runNext` 统一推进模拟运行。运行、记录和曲线均由浏览器脚本使用内置示例生成。
