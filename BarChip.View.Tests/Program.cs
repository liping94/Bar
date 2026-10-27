using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Linq;
using BarChip.Common.Enums;
using BarChip.Common.Models;
using BarChip.Share.Uc;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using BarChip.View.Models;
using BarChip.View.Profiles;
using BarChip.View.Uc.UcMetering.ViewModels;
using BarChip.View.Uc.UcMetering.Views;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FileOperation;
using Prism.Modularity;
using Prism.Regions;
using NumericUpDown = HandyControl.Controls.NumericUpDown;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // 不启动正式应用，不加载设备，也不读写用户的 Param 文件。
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        FlowResources();
        var tests = new (string Name, Action Run)[]
        {
            ("源表档位配置、单位去重、草稿保存与回滚", TestSourceMeterProfiles),
            ("源表型号选择、失效引用、EA 迁移与保存引用保护", TestSourceMeterSelectionsAndReferences),
            ("源表绑定与档位变化、全工位同步、保存失败隔离与重载", TestSourceRangeSynchronization),
            ("源表真实 WPF、单位预览与统一深浅主题", TestSourceMeterWpf),
            ("测试条件档位值对象、采样延时、工位隔离、保存恢复及主题", TestInstrumentRanges),
            ("权限目录、迁移和默认拒绝", TestPermissionCatalog),
            ("用户角色事务、凭据与拒绝优先", TestPermissionPersistence),
            ("用户与角色真实编辑、粒度保存及预览", TestPermissionEditor),
            ("新增角色空白草稿、必填校验、保存和撤销", TestPermissionNewRole),
            ("新增角色真实 WPF 点击、输入及权限保存", TestPermissionNewRoleView),
            ("菜单和页签隐藏、账号切换及权限撤回", TestPermissionVisibility),
            ("Prism 直接导航与子页签边界", TestPermissionNavigation),
            ("硬件写入与配置保存执行入口鉴权", TestPermissionCommands),
            ("EA 条件工位隔离、修改通知、保存恢复及旧文件兼容", TestEaConditionPersistence),
            ("EA 条件实际输入、扫描模式、矢量图标、换行及主题", TestEaConditionView),
            ("全局样式目录及延迟资源依赖完整性", TestSharedStyleResources),
            ("全局复选框取消勾选保留焦点、悬停、三态和深浅主题", TestSharedCheckBoxStates),
            ("温度校准独立草稿、保存回滚、旧文件和型号复制", TestTemperatureCalibrationPersistence),
            ("温度校准设备设置、查询、启停与故障回读", TestTemperatureCalibrationDevices),
            ("温度校准实际 WPF、精简操作、主题和双语", TestTemperatureCalibrationView),
            ("校准草稿、有效数字、工位增删与旧文件兼容", TestCalibrationDrafts),
            ("校准参数持久化、保存失败回滚与区域数字", TestCalibrationPersistence),
            ("校准动态光谱点、稳定身份、重排删除及旧数据迁移", TestCalibrationSpectralPoints),
            ("校准型号切换、统一保存与工位隔离", TestCalibrationModelLifecycle),
            ("校准实际 WPF、矩阵、无边框主题与中英切换", TestCalibrationView),
            ("校准主菜单导航、页面复用与返回后保存", TestCalibrationNavigation),
            ("温度条件校验、工位隔离、保存恢复与旧文件兼容", TestTemperatureConfiguration),
            ("温度条件型号复制、工位依赖与快照隔离", TestTemperatureModelCopy),
            ("温度实际 WPF、模式切换、选色确认取消与主题", TestTemperatureView),
            ("温度条件真实页签、工位切换与统一保存", TestTemperatureNavigation),
            ("首页温度实测、边界、工位隔离与配置更新", TestStationTemperatureReadings),
            ("首页温度卡片实际 WPF、主题对比度与响应布局", TestStationTemperatureCards),
            ("CSV 表头预览与真实导出一致", TestCsvExportPreviewParity),
            ("CSV 模板完整文件、稳定身份、格式与原子写入", TestCsvTemplateDocument),
            ("CSV 模板字段选择、批量生成、撤销与持久化", TestCsvTemplateEditing),
            ("CSV 模板公共对象属性发现、绑定和快照", TestCsvPublicSources),
            ("CSV 模板工位独立条件、ITH命名和规则恢复", TestCsvGroupedLayout),
            ("CSV 模板导出名称特性、工位前缀与绑定稳定性", TestCsvExportNames),
            ("CSV 模板数组索引、完整条件与点位重排", TestCsvArrayHeaders),
            ("CSV 模板逐行内容列、任意位置与分组一致性", TestCsvFlexibleColumns),
            ("CSV 模板逐 Chip 推断来源、快照与失败保护", TestCsvRowSources),
            ("CSV 模板型号复制、依赖重映射与失败回退", TestCsvTemplateModels),
            ("CSV 模板实际 WPF 选择、完整预览与主题", TestCsvTemplateView),
            ("CSV 模板页签顺序、草稿与独立权限", TestCsvTemplateNavigation),
            ("合格条件闭区间、缺测、快照及 ResultItem 扩展", TestQualificationEvaluation),
            ("合格条件光谱点身份、重复结果及分组校验", TestQualificationPoints),
            ("合格条件属性与行独立、点位和工位生命周期", TestQualificationLifecycle),
            ("合格条件统一保存、非法阻断及旧配置迁移", TestQualificationPersistence),
            ("合格条件与分档实际 Action、脚本及 Chip 隔离", TestQualificationAction),
            ("合格条件生产流程自动判定及冻结配置", TestQualificationOperation),
            ("合格条件实际 WPF 控件、过滤、输入、响应布局及主题", TestQualificationView),
            ("合格条件实际导航与保存全部", TestQualificationNavigation),
            ("合格条件型号复制与配置隔离", TestQualificationModelCopy),
            ("合格与分档行复选框控制参与计算、编辑及恢复", TestRuleParticipationCheckboxes),
            ("合格与分档行参与状态保存及实际 Action 判定", TestRuleParticipationPersistenceAndAction),
            ("分档元数据及按稳定点位身份读取测试结果", TestClassificationMetadata),
            ("分档十档边界、NG、冲突和配置快照", TestClassificationEvaluation),
            ("分档集合每点独立匹配及缺失/重复数据", TestClassificationCollectionEvaluation),
            ("分档结果上报、点位身份与跨 Chip 快照隔离", TestClassificationResultCapture),
            ("分档实际脚本、运行记录、CSV 和主题明细", TestClassificationOperation),
            ("分档集合展开、过滤、排序、删除与工位隔离", TestClassificationPointLifecycle),
            ("分档统一保存、旧文件迁移与非法配置阻断", TestClassificationPersistence),
            ("分档实际 WPF 控件、下拉过滤、范围输入与深浅主题", TestClassificationView),
            ("分档鼠标命中、下拉选择、选中底色及表头对齐", TestClassificationInteraction),
            ("分档选色器色块定位、屏幕边缘避让与关闭", TestClassificationColorPlacement),
            ("分档 Prism 导航、修改标记与保存全部", TestClassificationNavigation),
            ("工位曲线草稿隔离、统一保存、重启与删除", TestStationCurveIsolation),
            ("同 ID 工位曲线的首页、对比与历史隔离", TestStationCurveRuntime),
            ("旧公共曲线迁移、工位独立、型号复制与切换", TestStationCurveMigrationAndCopy),
            ("曲线类型持久化、快照隔离、版本冲突与保存失败", TestCurvilinearLibrary),
            ("曲线类型草稿、任意多轴、删除迁移及复制", TestCurvilinearDrafts),
            ("曲线配置多图同步、数据隔离、独立轴和手动范围", TestCurvilinearRendering),
            ("曲线编辑器实际 WPF、绑定、主题和截图", TestCurvilinearView),
            ("工位曲线坐标的 Prism 子导航、顺序及草稿隔离", TestCurvilinearNavigation),
            ("曲线类型编辑器保存后首页实际曲线同步更新", TestCurvilinearHomepage),
            ("图表应用关系持久化、数据契约、冲突与回滚", TestCurvilinearBindings),
            ("曲线来源自动发现、关联冲突、迁移和导入", TestCurvilinearActionSources),
            ("多 LIV 节点重复扫描与自定义 Action 通用出图", TestCurvilinearActionExecution),
            ("空白类型稳定身份、重启与升级失败重试", TestCurvilinearV3Identity),
            ("共用 X 多列 Y、逐点兼容与原子校验", TestCurvilinearV3SharedX),
            ("Y 轴横竖标题、多轴避让、主题及实际渲染", TestCurvilinearV3Titles),
            ("设备 Key 旧文件迁移、显式清空、草稿与快照隔离", TestStationKeysMigration),
            ("多源表 Key 执行、工位隔离、设备替换与脚本", TestStationKeyExecution),
            ("流程 Key 只读解析、设备刷新与 WPF 绑定", TestStationKeyFlowView),
            ("首页 Prism 首次导航与重复进入计时", TestOperationStartup),
            ("首页骨架、慢配置、重试与离开页面", TestOperationLoading),
            ("测试型号迁移、模块复制、切换与删除约束", TestModelPersistence),
            ("测试型号弹窗紧凑布局与模块折叠", TestModelDialogCompactLayout),
            ("型号切换通知、工位重绑定与加载失败回退", TestModelSwitching),
            ("型号切换重建实时曲线并保留会话历史", TestOperationModelSwitch),

            ("本次运行结果、复测统计与新会话隔离", TestProductionSessionStatistics),
            ("工厂接口 Prism 注入、调用方选库与多实体隔离", TestDataServiceInjection),
            ("首页设置草稿、取消、保存回滚与弹窗布局", TestOperationSettings),
            ("首页图表虚拟化、可见性与绘制合并", TestOperationPlotVirtualization),
            ("首页卡片比例、单图放大、实时同步与滚轮分流", TestOperationChartInteraction),
            ("手动轴多轴缩放平移边界与自动范围切换", TestOperationChartBounds),
            ("曲线逐点及批次追加、快照隔离与并发采集", TestOperationStreamingBuffers),
            ("IRVR 实时 WPF、暂停停止、历史隔离与最终记录", TestOperationStreamingView),
            ("首页加载不等待硬件连接及超时提示", TestOperationHardwareLoading),
            ("测试参数实际布局、底色选中、工位隔离和保存恢复", TestParameterWorkspace),
            ("首页配置、光谱点、两种模式与 Bar/Chip 统计", TestOperationModes),
            ("首页 LIV、光谱与 IRVR 图表及配置同步", TestOperationChartConfiguration),
            ("首页独立控制、暂停停止与结束处理边界", TestOperationControl),
            ("首页整根 Bar 工位顺序、结束边界与故障阻断", TestOperationFlowOrder),
            ("首页公共 Bar 范围、工位独立进度与实际 WPF 显示", TestOperationSharedRange),
            ("首页整线与本站复测、历史保留、校验及中断恢复", TestOperationRetest),
            ("首页实际 WPF、ScottPlot、响应布局与绑定", TestOperationView),
            ("首页良率浮层、Chip 去重、图表切换与主题", TestOperationYield),
            ("料盒类型、四角排列、总孔位、保存恢复与实际选择", TestOperationMagazines),
            ("卡片组合、配置引用、重复进入及其它配置保留", TestComposition),
            ("参数行增删与序号", TestRows),
            ("连续保存、派生参数行、算法反显及空参数恢复", TestPersistence),
            ("缺失及重复配置、无效算法", TestInvalidConfiguration),
            ("初始化任务和配置对象复用", TestInitialization),
            ("实际 WPF 模板、编辑绑定及增删命令", TestViewBindings),
            ("光谱工位切换、参数保存恢复及删除清理", TestSpectralConditions),
            ("光谱实际 WPF 模板、单值编辑及增删命令", TestSpectralViewBindings),
            ("流程配置工位隔离、保存恢复和缺失 Action", TestFlowPersistence),
            ("开始结束节点的界面配置、执行、状态与保存恢复", TestFlowBoundaryView),
            ("流程执行工位快照、派生参数和多次执行隔离", TestFlowRuntimeSnapshot),
            ("流程试运行实际按钮、顺序、快照、脚本和日志停靠", TestFlowRunView),
            ("流程试运行校验阻断、失败、停止及页面生命周期", TestFlowRunLifecycle),
            ("流程试运行等待协作停止、原生异常和构造错误", TestFlowRunStopWait),
            ("流程试运行容器与工位设备服务完整链路", TestFlowRunHardware),
            ("流程实际画布、端口、属性、缩放和删除", TestFlowView),
            ("流程参数默认校验反馈与恢复", TestFlowParameterValidation),
            ("流程连线两端改接、校验回退和拖动取消", TestFlowReconnect),
            ("流程独立浮层、手形平移和指针恢复", TestFlowTools),
            ("流程特性图标、图片资源、回退与主题", TestFlowIcons),
            ("流程实际 Monaco 离线编辑、诊断、应用和取消", TestFlowMonaco),
            ("首页默认导航、手动切换和空菜单事件", TestHomeNavigation),
            ("空配置、旧文件迁移及重复 ID 检查", TestStationMigration),
            ("实际 Prism 嵌套导航、工位切换、删除与全量保存", TestStationNavigation),
            ("重启后首工位反显与无效配置首页处理", TestRestoredNavigation),
            ("主题即时更新、页面状态、图标、权限控件和重复切换", TestThemeResources),
            ("通用及参数下拉项、主按钮状态与打开时主题切换", TestThemeControlStates),
            ("用户与角色双页实际控件、选中文字及深浅色对比度", TestThemeContrast),
            ("工位、条件页签的选中悬停与图标对比度", TestThemeSelectionStates),
            ("主题偏好恢复、异常回退和保存失败提示", TestThemePersistence),
            ("标题栏主题菜单、互斥、键盘关闭和语言更新", TestThemeMenu),
            ("运控配置、连接状态、工位快照和 Action／脚本接入", TestMotionHardwareIntegration),
            ("运控工位选择、保存恢复和配置页面实际布局", TestMotionHardwareView),
            ("硬件配置保存、草稿隔离、失败回滚及稳定 ID", TestHardwarePersistence),
            ("硬件连接成功、失败、取消及资源释放", TestHardwareConnections),
            ("工位设备实际注入、快照、脚本和占用状态", TestStationDeviceAccess),
            ("硬件 TCP 会话真实建立且不发送设备命令", TestHardwareTcp),
            ("硬件 WPF 数据模板、字段绑定、状态及主题切换", TestHardwareView),
            ("工位硬件编辑、状态下拉、目录刷新与取消隔离", TestStationHardwareEditor),
            ("真实工位弹窗文字对比度、滚轮隔离与下拉关闭", TestStationDialogInteraction),
            ("新增工位实际入口、底层列表背景及主题切换", TestStationAddBackground),
            ("工位硬件卡片、布局、共享选择与统一保存恢复", TestStationHardwareSummary),
            ("登录页实际控件、深浅主题及认证命令", TestLoginView),
            ("账号切换、密码验证、持久化与保存失败回滚", TestAccountDialogAuthentication),
            ("新增用户保存后切换列表同步、实际下拉及登录", TestAccountDialogUserRefresh),
            ("真实新增用户按钮、表单保存及关闭后打开切换列表", TestAccountDialogCreatedUserReopen),
            ("切换用户弹窗打开、关闭重开及模型更换的数据刷新", TestAccountDialogRefreshLifecycle),
            ("账号弹窗实际输入、显隐、键盘与无描边主题", TestAccountDialogViews),
            ("首页菜单通过 HandyControl Dialog 打开两个账号弹窗", TestAccountDialogHomeEntry),
            ("计量参数行复选框默认可见与无描边输入", TestAccountCheckboxVisibility)
        };
        var failures = 0;
        if (args.Length == 2 && args[0] == "--filter")
            tests = tests.Where(test => test.Run.Method.Name.Contains(args[1], StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (var test in tests)
        {
            try
            {
                using var permissions = new PermissionTestSession();
                test.Run();
                Console.WriteLine($"[PASS] {test.Name}");
            }
            catch (Exception ex)
            {
                failures++;
                Console.WriteLine($"[FAIL] {test.Name}\n{ex}");
            }
        }
        application.Shutdown();
        Console.WriteLine($"通过 {tests.Length - failures}/{tests.Length}");
        return failures == 0 ? 0 : 1;
    }

    private static AppContext CreateContext()
    {
        var context = new AppContext { Condition = new ProcessCondition() };
        context.Condition.StationConditions.Add(new StationCondition());
        context.Condition.StationConditions.Add(new StationCondition());
        context.Condition.NormalizeStations();
        return context;
    }

    private static MeteringConditionViewModel CreateMeteringPage(AppContext context, int index = 0)
    {
        var page = new MeteringConditionViewModel(context);
        var id = context.Condition?.StationConditions.ElementAtOrDefault(index)?.Id ?? Guid.Empty;
        NavigatePage(page, id);
        return page;
    }

    private static void NavigatePage(INavigationAware page, Guid id)
    {
        var navigation = new NavigationContext(null!, new Uri("StationPage", UriKind.Relative));
        navigation.Parameters.Add(BarChip.View.Constant.StationNavigation.StationId, id);
        page.OnNavigatedTo(navigation);
    }

    private static void TestComposition()
    {
        var context = CreateContext();
        var page = CreateMeteringPage(context);
        var items = context.Condition!.StationConditions![0].MeteringCondition!.Items!;
        Assert(page.Cards.Count == 4 && page.Cards[0] is IthMeteringViewModel
               && page.Cards[1] is RsMeteringViewModel
               && page.Cards[2].Condition.Type == DataType.Iop
               && page.Cards[3].Condition?.Type == DataType.PoBpo, "页面应固定显示 Ith、Rs、Iop、PoBpo。");
        Assert(page.Cards.All(card => items.Contains(card.Condition)), "卡片必须直接持有保存对象。");
        Assert(context.Condition.StationConditions[1].MeteringCondition!.Items is null, "不应修改第二工位。");

        var other = new ConditionItem { Title = "其它参数" };
        items.Insert(0, other);
        items.Move(2, 1); // 文件顺序不能改变页面布局或参数归属。
        page.Cards[0].Condition.Title = "已保存标题";
        var reopened = CreateMeteringPage(context);
        Assert(items.Count == 5 && ReferenceEquals(items[0], other), "重新进入不得增加重复配置或丢弃其它配置。");
        Assert(ReferenceEquals(reopened.Cards[0].Condition, page.Cards[0].Condition), "应按类型复用配置。");
        Assert(reopened.Cards[0].Condition.Title == "已保存标题", "不得覆盖已有标题。");
    }

    private static void TestRows()
    {
        var card = CreateMeteringPage(CreateContext()).Cards[0];
        for (var i = 0; i < 3; i++)
            card.AddSectionCommand.Execute(card.AddFunItems[0]);
        var rows = card.Condition.ConditionItems;
        card.DeleteItemCommand.Execute(rows[1]);
        card.PopupExpanded = true;
        card.AddSectionCommand.Execute(card.AddFunItems[1]);
        Assert(rows.Select(row => row.Index).SequenceEqual(new[] { 0, 2, 3 }), "删除中间行后不能生成重复序号。");
        Assert(rows.Last().Name == "Ith3" && !card.PopupExpanded, "新增行应命名并关闭菜单。");
        card.AddSectionCommand.Execute(null);
        card.DeleteItemCommand.Execute(null);
        Assert(rows.Count == 3, "空命令参数应忽略。");
    }

    private static void TestPersistence()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"BarChip-metering-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "Param");
        try
        {
            var context = CreateContext();
            var page = CreateMeteringPage(context);
            var ith = page.Cards[0];
            var rs = page.Cards[1];
            ith.Condition.Title = "自定义 Ith";
            ith.Condition.Func = ith.FuncItems[1];
            rs.Condition.Func = rs.FuncItems[1];
            ith.AddSectionCommand.Execute(ith.AddFunItems[0]);
            var simple = (SimpleConditionItem)ith.Condition.ConditionItems[0];
            simple.Name = "电流区间";
            simple.Start = 12.5;
            simple.End = 28.5;
            rs.AddSectionCommand.Execute(rs.AddFunItems[0]);
            var extended = (ExtendConditionItem)rs.Condition.ConditionItems[0];
            extended.Start = 5;
            extended.End = 10;
            extended.IthStartEnable = true;
            extended.IthEndEnable = true;
            rs.Condition.ConditionItems.Add(new SingleConditionWithIth
            {
                Name = "单值", Value = 7.5, IthEnable = true, Index = 1,
                AddFunItem = new AddFunItem { Description = "单值", AddMode = FuncAddMode.SpecifiedCur }
            });

            Assert(LocalStorage.Instance.WriteAsync(path, context.Condition).GetAwaiter().GetResult(), "第一次保存失败。");
            simple.End = 31.5;
            Assert(LocalStorage.Instance.WriteAsync(path, context.Condition).GetAwaiter().GetResult(), "覆盖保存失败。");
            Assert(!File.Exists(path + ".tmp"), "成功保存后不应残留临时文件。");

            var restored = LocalStorage.Instance.GetAsync<ProcessCondition>(path).GetAwaiter().GetResult();
            var loaded = CreateMeteringPage(new AppContext { Condition = restored });
            var loadedIth = loaded.Cards[0];
            var loadedRs = loaded.Cards[1];
            Assert(loadedIth.Condition.Title == "自定义 Ith", "标题未恢复。");
            Assert(loadedIth.Condition.ConditionItems[0] is SimpleConditionItem
                   { Name: "电流区间", Start: 12.5, End: 31.5 }, "未恢复第二次保存的区间。");
            Assert(loadedRs.Condition.ConditionItems[0] is ExtendConditionItem
                   { Start: 5, End: 10, IthStartEnable: true, IthEndEnable: true }, "扩展参数类型或字段丢失。");
            Assert(loadedRs.Condition.ConditionItems[1] is SingleConditionWithIth
                   { Value: 7.5, IthEnable: true }, "单值参数类型或字段丢失。");
            Assert(ReferenceEquals(loadedIth.Condition.Func, loadedIth.FuncItems[1])
                   && ReferenceEquals(loadedRs.Condition.Func, loadedRs.FuncItems[1]), "恢复算法必须引用可选列表中的对象。");

            foreach (var card in loaded.Cards)
                card.Condition.ConditionItems.Clear();
            Assert(LocalStorage.Instance.WriteAsync(path, restored).GetAwaiter().GetResult(), "空参数保存失败。");
            var empty = LocalStorage.Instance.GetAsync<ProcessCondition>(path).GetAwaiter().GetResult();
            var emptyPage = CreateMeteringPage(new AppContext { Condition = empty });
            Assert(emptyPage.Cards.Count == 4 && emptyPage.Cards.All(card => card.Condition.ConditionItems.Count == 0),
                "固定卡片应显示，但空参数集合不能补回默认行。");
        }
        finally
        {
            // 只清理本次测试创建的两个具体文件，不递归操作目录。
            File.Delete(path);
            File.Delete(path + ".tmp");
            Directory.Delete(directory);
        }
    }

    private static void TestInvalidConfiguration()
    {
        AssertThrows<InvalidDataException>(() => CreateMeteringPage(new AppContext()));
        var missing = CreateContext();
        missing.Condition!.StationConditions!.Clear();
        AssertThrows<InvalidDataException>(() => CreateMeteringPage(missing));
        var duplicate = CreateContext();
        var page = CreateMeteringPage(duplicate);
        duplicate.Condition!.StationConditions![0].MeteringCondition!.Items!.Add(page.Cards[0].Condition);
        AssertThrows<InvalidDataException>(() => CreateMeteringPage(duplicate));
        AssertThrows<InvalidDataException>(() => new IthMeteringViewModel(new ConditionItem
        {
            Func = new FuncItem { FuncMode = (FuncMode)999 }
        }));
        var legacy = new IthMeteringViewModel(new ConditionItem { ConditionItems = null! });
        legacy.AddSectionCommand.Execute(legacy.AddFunItems[0]);
        Assert(legacy.Condition.ConditionItems.Count == 1, "旧文件中的 null 集合应能继续编辑。");
    }

    private static void TestInitialization()
    {
        var context = CreateContext();
        var original = context.Condition;
        var first = context.InitParam;
        var second = context.InitParam;
        Task.WhenAll(first, second).GetAwaiter().GetResult();
        Assert(ReferenceEquals(first, second), "初始化任务必须复用。");
        var page = CreateMeteringPage(context);
        page.Cards[0].Condition.Title = "尚未保存的编辑";
        context.InitParam.GetAwaiter().GetResult();
        Assert(ReferenceEquals(context.Condition, original)
               && page.Cards[0].Condition.Title == "尚未保存的编辑", "再次初始化不得替换编辑对象。");
    }

    private static void TestViewBindings()
    {
        FlowResources();
        using var listener = new BindingErrors();
        var source = PresentationTraceSources.DataBindingSource;
        var oldLevel = source.Switch.Level;
        source.Switch.Level = SourceLevels.Warning;
        source.Listeners.Add(listener);
        try
        {
            var page = CreateMeteringPage(CreateContext());
            foreach (var card in page.Cards)
                card.AddSectionCommand.Execute(card.AddFunItems[0]);
            var single = new SingleConditionWithIth
            {
                Name = "单值", Index = 1, Value = 8,
                AddFunItem = new AddFunItem { Description = "单值", AddMode = FuncAddMode.SpecifiedCur }
            };
            page.Cards[0].Condition.ConditionItems.Add(single);
            var view = new MeteringConditionView { DataContext = page };
            using var host = new HwndSource(new HwndSourceParameters("MeteringBindingTests")
            {
                Width = 1000, Height = 700, PositionX = -32000, PositionY = -32000,
                WindowStyle = unchecked((int)0x80000000) // 无 WS_VISIBLE 的隐藏窗口。
            });
            host.RootVisual = view;
            Layout(view);
            var cards = Descendants<IthMeteringView>(view).ToArray();
            Assert(cards.Length == 4, "四个计量卡片均应复用现有编辑视图。");
            Assert(ReferenceEquals(cards[0].DataContext, page.Cards[0])
                   && ReferenceEquals(cards[1].DataContext, page.Cards[1]), "模板不能自动创建另一份 ViewModel。");
            var frames = Descendants<ContainerFrame>(view).ToArray();
            page.Cards[0].Condition.Title = "更新后的标题";
            Assert(frames[0].Title == "更新后的标题", "标题通知未传到卡片。");
            Assert(frames.All(frame => ((Button)frame.Template.FindName("CloseButton", frame)).Visibility == Visibility.Collapsed),
                "代码固定的卡片不应显示关闭按钮。");

            var algorithm = Descendants<ListBox>(cards[0]).Single(list => ReferenceEquals(list.ItemsSource, page.Cards[0].FuncItems));
            Assert(ReferenceEquals(algorithm.SelectedItem, page.Cards[0].Condition.Func), "算法选中项未反显。");
            algorithm.SetCurrentValue(Selector.SelectedItemProperty, page.Cards[0].FuncItems[1]);
            Assert(ReferenceEquals(page.Cards[0].Condition.Func, page.Cards[0].FuncItems[1]), "算法选择未写回配置。");

            var row = page.Cards[0].Condition.ConditionItems[0];
            var name = Descendants<TextBox>(cards[0]).Single(box => ReferenceEquals(box.DataContext, row)
                && BindingOperations.GetBinding(box, TextBox.TextProperty)?.Path.Path == "Name");
            name.SetCurrentValue(TextBox.TextProperty, "界面输入");
            Assert(row.Name == "界面输入", "名称应在失去焦点前写回配置。");
            var start = Descendants<NumericUpDown>(cards[0]).Single(input => ReferenceEquals(input.DataContext, row)
                && BindingOperations.GetBinding(input, NumericUpDown.ValueProperty)?.Path.Path == "Start");
            start.SetCurrentValue(NumericUpDown.ValueProperty, 42d);
            Assert(((SimpleConditionItem)row).Start == 42, "数值未写回配置。");
            var ithCheck = Descendants<CheckBox>(cards[1]).First();
            ithCheck.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            Assert(((ExtendConditionItem)page.Cards[1].Condition.ConditionItems[0]).IthStartEnable, "Ith 区间选项未写回配置。");
            var singleCheck = Descendants<CheckBox>(cards[0]).Single(box => ReferenceEquals(box.DataContext, single));
            singleCheck.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            Assert(single.IthEnable, "单值 Ith 选项未写回配置。");

            var delete = Descendants<Button>(cards[0]).Single(button => ReferenceEquals(button.CommandParameter, row));
            Assert(ReferenceEquals(delete.Command, page.Cards[0].DeleteItemCommand), "删除命令必须属于当前卡片。");
            delete.Command.Execute(delete.CommandParameter);
            Layout(view);
            Assert(!page.Cards[0].Condition.ConditionItems.Contains(row), "删除按钮没有删除配置行。");

            // Popup 子树单独布局，检查按钮绑定而不显示弹窗。
            var popup = Descendants<Popup>(cards[0]).Single();
            Layout((FrameworkElement)popup.Child);
            var add = Descendants<Button>(popup.Child).First(button => button.CommandParameter is AddFunItem);
            Assert(ReferenceEquals(add.Command, page.Cards[0].AddSectionCommand), "添加菜单未连接卡片命令。");
            add.Command.Execute(add.CommandParameter);
            Layout(view);
            Assert(page.Cards[0].Condition.ConditionItems.Count == 2, "添加菜单没有更新配置。");
            Assert(listener.Messages.Count == 0, string.Join(Environment.NewLine, listener.Messages));
        }
        finally
        {
            source.Listeners.Remove(listener);
            source.Switch.Level = oldLevel;
        }
    }

    private static void TestHomeNavigation()
    {
        FlowResources();
        var manager = DispatchProxy.Create<IRegionManager, NavigationRecorder>();
        var recorder = (NavigationRecorder)(object)manager;
        var catalog = new ModuleCatalog();
        catalog.AddModule<MainNavigationModule>(InitializationMode.OnDemand);
        catalog.Modules.Single().State = ModuleState.Initialized;
        // 此测试只验证首页的菜单事件；模块已加载，不实例化其它业务页面。
        var home = new HomePageViewModel(manager, new OnDemandModuleLoader(null!, catalog), CreateContext(), new BarChip.View.Services.ThemeService());
        // 使用生产 XAML 的菜单及事件绑定，省略无关外观和需要完整 Prism 容器的其它区域。
        var document = XDocument.Load(Path.Combine(System.AppContext.BaseDirectory, "Fixtures", "HomePageView.xaml"));
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XNamespace handy = "https://handyorg.github.io/handycontrol";
        var original = document.Descendants(presentation + "ListBox")
            .Single(element => (string?)element.Attribute(xaml + "Name") == "MainMenuList");
        var markup = new XElement(original);
        markup.RemoveNodes();
        markup.Add(new XElement(original.Element(handy + "Interaction.Triggers")!));
        markup.Attribute("ItemContainerStyle")!.Remove();
        markup.Attribute("Tag")!.Remove();
        foreach (var declaration in document.Root!.Attributes().Where(attribute => attribute.IsNamespaceDeclaration))
            markup.SetAttributeValue(declaration.Name, declaration.Value);
        var menu = (ListBox)XamlReader.Parse(markup.ToString());
        menu.DataContext = home;
        using var host = new HwndSource(new HwndSourceParameters("HomeMenuTests")
        {
            Width = 300, Height = 600, PositionX = -32000, PositionY = -32000,
            WindowStyle = unchecked((int)0x80000000)
        });
        host.RootVisual = menu;
        Layout(menu);

        var loaded = Dispatcher.CurrentDispatcher.InvokeAsync(() => home.LoadedCommand.ExecuteAsync(null)).Task.Unwrap();
        var timer = Stopwatch.StartNew();
        while (!loaded.IsCompleted && timer.Elapsed < TimeSpan.FromSeconds(5))
            Layout(menu);
        Assert(loaded.IsCompleted, "首页初始化未完成。");
        loaded.GetAwaiter().GetResult();
        Assert(recorder.Targets.LastOrDefault() == nameof(OperationView), "首页未导航到默认操作页。");
        Assert(recorder.Targets.Count == 1, "初始菜单设置与选择事件重复导航。");

        menu.SelectedIndex = 1;
        Layout(menu);
        Assert(recorder.Targets.LastOrDefault() == nameof(TestSettingView), "手动切换未传入当前选中的菜单。");
        var navigationCount = recorder.Targets.Count;
        menu.SelectedItem = null;
        home.MenuChangedCommand.Execute(null);
        home.MenuInfos!.Clear();
        Layout(menu);
        Assert(recorder.Targets.Count == navigationCount, "取消选中或空事件不能发起导航。");
    }

    private static void Layout(FrameworkElement view)
    {
        view.Measure(new Size(1000, 700));
        view.Arrange(new Rect(0, 0, 1000, 700));
        view.UpdateLayout();
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        view.UpdateLayout();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
                yield return match;
            foreach (var descendant in Descendants<T>(child))
                yield return descendant;
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static void AssertDefaultInputStyle(Control input)
    {
        Assert(input.ReadLocalValue(FrameworkElement.StyleProperty) == DependencyProperty.UnsetValue
            && ReferenceEquals(input.Style, Application.Current.FindResource(input.GetType())),
            $"{input.Name} 未使用 HandyControl 默认输入控件样式。");
        foreach (var property in new[] { Control.TemplateProperty, Control.BackgroundProperty, Control.ForegroundProperty,
            Control.BorderBrushProperty, Control.BorderThicknessProperty })
            Assert(input.ReadLocalValue(property) == DependencyProperty.UnsetValue, $"{input.Name} 仍覆盖 {property.Name}。");
    }

    private static void AssertThrows<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"预期异常 {typeof(T).Name}。");
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Messages { get; } = new();
        public override void Write(string? message) { if (message is not null) Messages.Add(message); }
        public override void WriteLine(string? message) { if (message is not null) Messages.Add(message); }
    }
}

public class NavigationRecorder : DispatchProxy
{
    public List<string> Targets { get; } = new();
    private readonly RegionManager _regions = new();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod?.Name == "get_Regions") return _regions.Regions;
        if (targetMethod?.Name == nameof(IRegionManager.RequestNavigate))
        {
            Targets.Add(args![1]!.ToString()!);
            return null;
        }
        throw new NotSupportedException(targetMethod?.Name);
    }
}

