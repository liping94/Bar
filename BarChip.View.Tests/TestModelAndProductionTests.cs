using System.IO;
using BarChip.View.Conditions;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Store;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Newtonsoft.Json;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestModelDialogCompactLayout()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bar-model-dialog-" + Guid.NewGuid().ToString("N"));
        try
        {
            var legacy = Path.Combine(folder, "legacy");
            Directory.CreateDirectory(legacy);
            var existing = new ProcessCondition();
            existing.StationConditions.Add(new StationCondition());
            existing.StationConditions.Add(new StationCondition());
            existing.NormalizeStations();
            File.WriteAllText(Path.Combine(legacy, "Param"), JsonConvert.SerializeObject(existing,
                new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto }));
            var store = new TestModelStore(Path.Combine(folder, "models"), legacy);
            var context = new AppContext("Param", modelStore: store);
            var vm = new TestModelDialogViewModel(context);
            var view = new TestModelDialogView { DataContext = vm };
            var host = new System.Windows.Window
            {
                Content = view, Width = 820, Height = 590, Left = -32000, Top = -32000,
                WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
                ShowActivated = false, ShowInTaskbar = false,
                WindowStyle = System.Windows.WindowStyle.None
            };
            try
            {
                host.Show();
                TrialTask(view, async () =>
                {
                    await vm.LoadedCommand.ExecuteAsync(null);
                    await AwaitTrial(() => vm.Models.Count == 1 || vm.Error.Length > 0);
                });
                Assert(vm.Models.Count == 1, $"型号列表未加载：{vm.Error}");
                OperationPreview(host, "model-dialog-detail.png");
                vm.StartCreateCommand.Execute(null);
                view.UpdateLayout();
                Assert(view.ActualWidth <= 800 && view.ActualHeight <= 570,
                    "型号管理弹窗仍占用过大的屏幕空间。");
                var groups = Descendants<System.Windows.Controls.Expander>(view).ToArray();
                Assert(groups.Length == 3 && groups[0].IsExpanded && groups.Skip(1).All(g => !g.IsExpanded),
                    "复制模块没有按分组收起。");
                OperationPreview(host, "model-dialog-compact.png");
                if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("BAR_FLOW_PREVIEW_DIR")))
                {
                    var theme = new ThemeService(Path.Combine(folder, "theme"));
                    TrialTask(view, async () => { await theme.SetThemeAsync(ThemeMode.Light); });
                    view.UpdateLayout();
                    OperationPreview(host, "model-dialog-light.png");
                    TrialTask(view, async () => { await theme.SetThemeAsync(ThemeMode.Dark); });
                }
                vm.CreateBlankCommand.Execute(null);
                Assert(vm.SelectedSource is null && vm.SelectedCount == "已选 0 项",
                    "空白创建没有清除复制来源与模块。");
                vm.SelectedSource = vm.Models.Single();
                vm.TestModules[0].IsSelected = true;
                Assert(vm.OperationModules.Single(m => m.Module == ModelCopyModule.Stations) is
                    { IsSelected: true, IsRequired: true }, "选择工位测试参数没有自动包含工位结构。");
                groups[1].IsExpanded = true;
                vm.CancelCreateCommand.Execute(null);
                vm.StartCreateCommand.Execute(null);
                Assert(!vm.IsTestExpanded && !vm.IsCommonExpanded && vm.IsOperationExpanded,
                    "再次新增时没有恢复紧凑的默认折叠状态。");
            }
            finally { host.Close(); }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    private sealed class FailingProductionStore : IProductionRecordStore
    {
        public bool FailWrites { get; set; } = true;
        public Task InitializeAsync() => Task.CompletedTask;
        public void Append(ProductionTestRecord record)
        {
            if (FailWrites) throw new IOException("模拟磁盘写入失败");
        }
        public void MarkBarCompleted(Guid barId, DateTimeOffset timeUtc) { }
        public Task<ProductionSummary> QueryAsync(DateTimeOffset startUtc, DateTimeOffset endUtcExclusive) =>
            Task.FromResult(new ProductionSummary(0, 0, 0, 0, 0));
    }

    private static void TestProductionWriteFailure()
    {
        var path = Path.Combine(Path.GetTempPath(), "bar-write-test-" + Guid.NewGuid().ToString("N"));
        FlowResources();
        var services = OperationServices();
        var context = new AppContext(path) { Condition = new() };
        context.Condition.OperationCondition = new() { ChipsPerBar = 1, SlotsPerColumn = 1, MagazineColumns = 1 };
        context.Condition.StationConditions.Add(OperationStation(services, 0));
        using var hardware = new HardwareService(path + "-hw", new HardwareTestFactory());
        var store = new FailingProductionStore();
        var page = new OperationViewModel(context, new OperationTestFactory(services), hardware, store);
        var root = new System.Windows.Controls.Grid();
        TrialTask(root, async () =>
        {
            await page.LoadedCommand.ExecuteAsync(null);
            page.SlotInput = "1";
            page.SpecifySlotsCommand.Execute(null);
            await page.StartCommand.ExecuteAsync(null);
            Assert(page.CanRetryProductionStorage && !page.StartCommand.CanExecute(null) &&
                page.Message.Contains("测试记录写入失败") && page.RecordCount == 0,
                "写库失败没有明确提示并阻止继续开始测试。");
            store.FailWrites = false;
            await page.RetryProductionStorageCommand.ExecuteAsync(null);
            Assert(!page.CanRetryProductionStorage && page.RecordCount == 1,
                "重试写库成功后，未入库的结果未恢复至当前会话记录。");
        });
    }

    private static void TestModelSwitching()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bar-switch-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new TestModelStore(Path.Combine(folder, "models"), Path.Combine(folder, "legacy"));
            var context = new AppContext("Param", modelStore: store);
            context.InitParam.GetAwaiter().GetResult();
            var original = context.ActiveModel!;
            var stationId = Guid.NewGuid();
            context.Condition!.StationConditions.Add(new StationCondition
            {
                Id = stationId, Info = new StationInfo { Description = "原工位", Index = 0 }
            });
            Assert(context.HasUnsavedCondition, "工位修改没有标记为未保存。");
            Assert(context.SaveAsync().GetAwaiter().GetResult(), "保存原型号参数失败。");
            context.PlotTypes.SaveAsync(PlotTestFixtures.Create("source-curve", "来源曲线"))
                .GetAwaiter().GetResult();
            var copied = store.CreateAsync("第二型号", "SECOND", original.Id,
                ModelCopyModule.Stations).GetAwaiter().GetResult();
            var notifications = 0;
            var curveNotifications = 0;
            context.PlotTypes.Changed += (_, _) => curveNotifications++;
            context.ActiveModelChanged += (_, args) =>
            {
                notifications++;
                Assert(args.Previous.Id == original.Id && args.Current.Id == copied.Info.Id,
                    "型号切换通知携带了错误身份。");
            };
            context.SwitchModelAsync(copied.Info.Id).GetAwaiter().GetResult();
            Assert(context.ActiveModel?.Id == copied.Info.Id && notifications == 1 &&
                context.Condition!.StationConditions.Single().Id != stationId &&
                context.PlotTypes.GetAll().Count == 0 && curveNotifications > 0,
                "型号切换没有立即换成目标工位配置并发送通知。");
            var originalFile = store.LoadAsync(original.Id).GetAwaiter().GetResult().ParameterPath;
            File.WriteAllText(originalFile, "{ invalid json");
            var failed = false;
            try { context.SwitchModelAsync(original.Id).GetAwaiter().GetResult(); }
            catch { failed = true; }
            Assert(failed && context.ActiveModel?.Id == copied.Info.Id && notifications == 1,
                "目标参数损坏时应保持当前型号，且不发送切换通知。");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    private static void TestOperationModelSwitch()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bar-session-switch-" + Guid.NewGuid().ToString("N"));
        try
        {
            FlowResources();
            var services = OperationServices();
            var store = new TestModelStore(Path.Combine(folder, "models"), Path.Combine(folder, "legacy"));
            var context = new AppContext("Param", modelStore: store);
            context.InitParam.GetAwaiter().GetResult();
            context.Condition!.OperationCondition = new() { ChipsPerBar = 1, SlotsPerColumn = 1, MagazineColumns = 1 };
            context.Condition.StationConditions.Add(OperationStation(services, 0));
            context.Condition.NormalizeStations();
            SeedOperationPlotTypes(context);
            Assert(context.SaveAsync().GetAwaiter().GetResult(), "原型号保存失败。");
            var target = store.CreateAsync("空测试参数", "EMPTY-TEST", context.ActiveModel!.Id,
                ModelCopyModule.Stations).GetAwaiter().GetResult();
            using var hardware = new HardwareService(Path.Combine(folder, "hardware"), new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(services), hardware,
                new InMemoryProductionRecordStore());
            var root = new System.Windows.Controls.Grid();
            TrialTask(root, async () =>
            {
                await page.LoadedCommand.ExecuteAsync(null);
                page.SlotInput = "1";
                page.SpecifySlotsCommand.Execute(null);
                Assert(page.StartCommand.CanExecute(null), $"原型号无法开始测试：{page.LoadError} {page.Message}");
                await page.StartCommand.ExecuteAsync(null);
                Assert(page.Results.Count == 1, $"原型号没有生成一条测试记录：{page.Message}，日志={string.Join(" | ", page.Logs.Select(l => l.Message))}");
                var record = page.Results.Single();
                var logs = page.Logs.Count;
                Assert(record.Charts.Count > 0 && logs > 0, "源型号没有生成曲线快照或日志。");
                await context.SwitchModelAsync(target.Info.Id);
                Assert(page.ActiveModelName == target.Info.Name && page.Stations.Single().Id != record.StationId
                    && page.Charts.Count == 0 && page.PlotTypes.GetAll().Count == 0,
                    "切换型号后当前工位、参数或实时曲线没有重建。");
                Assert(page.RecordCount == 1 && page.Results.Single() == record && record.Charts.Count > 0
                    && page.Logs.Count == logs, "型号切换清除了会话记录、历史曲线或日志。");
                page.SelectedResult = record;
                Assert(page.Charts.Count == record.Charts.Count && page.Charts.All(chart => chart.HistoricalConfiguration is not null),
                    "切换型号后无法查看旧记录的会话曲线快照。");
            });
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    private static void TestModelPersistence()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bar-model-test-" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(folder, "models");
        var legacy = Path.Combine(folder, "legacy");
        Directory.CreateDirectory(legacy);
        try
        {
            var originalId = Guid.NewGuid();
            var condition = new ProcessCondition();
            condition.StationConditions.Add(new StationCondition
            {
                Id = originalId, Info = new StationInfo { Description = "常温工位", Index = 0 },
                LivCondition = new LivCondition { StartCurrent = 42 }
            });
            File.WriteAllText(Path.Combine(legacy, "Param"), JsonConvert.SerializeObject(condition,
                new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto }));
            var store = new TestModelStore(root, legacy);
            var initial = store.InitializeAsync().GetAwaiter().GetResult();
            Assert(initial.Info.Code == "DEFAULT" && initial.Condition.StationConditions.Single().Id == originalId,
                "旧参数没有迁移成默认型号。");
            Assert(File.Exists(Path.Combine(legacy, "Param")), "迁移不应删除原参数文件。");
            var copied = store.CreateAsync("验证型号", "BAR-COPY", initial.Info.Id,
                ModelCopyModule.Run | ModelCopyModule.Liv).GetAwaiter().GetResult();
            Assert(copied.Condition.StationConditions.Count == 1 && copied.Condition.StationConditions[0].Id != originalId,
                "复制工位测试参数时没有生成新的工位身份。");
            Assert(copied.Condition.StationConditions[0].LivCondition?.StartCurrent == 42,
                "LIV 保存参数没有复制。");
            Assert(copied.Condition.StationConditions[0].Info?.DeviceBindings.Count == 0,
                "未勾选设备绑定时不应复制设备引用。");
            store.ActivateAsync(copied.Info.Id).GetAwaiter().GetResult();
            var reopened = new TestModelStore(root, legacy).InitializeAsync().GetAwaiter().GetResult();
            Assert(reopened.Info.Id == copied.Info.Id, "重启后未恢复当前型号。");
            var blocked = false;
            try { store.DeleteAsync(copied.Info.Id).GetAwaiter().GetResult(); }
            catch (InvalidOperationException) { blocked = true; }
            Assert(blocked, "当前型号不应被删除。");
            store.DeleteAsync(initial.Info.Id).GetAwaiter().GetResult();
            Assert(store.ListAsync().GetAwaiter().GetResult().Count == 1, "非当前型号删除失败。");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    private static void TestProductionRecordSqlite()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bar-production-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var database = Path.Combine(folder, "production.db");
        try
        {
            var store = new SqliteProductionRecordStore(database);
            store.InitializeAsync().GetAwaiter().GetResult();
            var bar = Guid.NewGuid(); var station = Guid.NewGuid(); var model = Guid.NewGuid();
            var today = DateTimeOffset.Now.Date;
            ProductionTestRecord Record(bool passed, int second) => new(Guid.NewGuid(),
                new DateTimeOffset(today.AddHours(10).AddSeconds(second)).ToUniversalTime(), model, "BAR-TEST",
                bar, "001", 1, "B001", 1, 1, new[] { station }, station, "工位一", 0, passed,
                12.3, 3.4, 640, "产品", "批次", "晶圆", "[]");
            store.Append(Record(true, 0));
            store.Append(Record(false, 1)); // A retest replaces the outcome, not the event.
            store.MarkBarCompleted(bar, new DateTimeOffset(today.AddHours(10).AddSeconds(2)).ToUniversalTime());
            var start = new DateTimeOffset(today).ToUniversalTime();
            var end = new DateTimeOffset(today.AddDays(1)).ToUniversalTime();
            var summary = store.QueryAsync(start, end).GetAwaiter().GetResult();
            Assert(summary.CompletedBars == 1 && summary.TotalChips == 1 && summary.OkChips == 0 && summary.NgChips == 1,
                "复测未按最新判定去重，或完成 Bar 统计错误。");
            var restored = new SqliteProductionRecordStore(database);
            restored.InitializeAsync().GetAwaiter().GetResult();
            Assert(restored.QueryAsync(start, end).GetAwaiter().GetResult() == summary,
                "SQLite 重启后未恢复统计数据。");
            Assert(restored.QueryAsync(end, end.AddDays(1)).GetAwaiter().GetResult().TotalChips == 0,
                "日期区间边界错误。");
            store.Append(new ProductionTestRecord(Guid.NewGuid(), end.AddHours(10), model, "BAR-TEST", bar,
                "001", 1, "B001", 1, 1, new[] { station }, station, "工位一", 0, true,
                12.3, 3.4, 640, "产品", "批次", "晶圆", "[]"));
            Assert(store.QueryAsync(start, end).GetAwaiter().GetResult().NgChips == 1,
                "次日复测不应改写前一天所选范围的统计。");
            Assert(store.QueryAsync(end, end.AddDays(1)).GetAwaiter().GetResult().OkChips == 1,
                "次日复测没有计入次日统计。");
            var partialBar = Guid.NewGuid(); var otherStation = Guid.NewGuid();
            store.Append(new ProductionTestRecord(Guid.NewGuid(), start.AddHours(11), model, "BAR-TEST", partialBar,
                "001", 2, "B002", 1, 1, new[] { station, otherStation }, station, "工位一", 0, true,
                null, null, null, "产品", "批次", "晶圆", "[]"));
            var partial = store.QueryAsync(start, end).GetAwaiter().GetResult();
            Assert(partial.TotalChips == 2 && partial.UnjudgedChips == 1 && partial.NgChips == 1,
                "工位测试尚未完成的 Chip 应计入未判定。");
            var invalidDatabase = Path.Combine(folder, "directory-as-database");
            Directory.CreateDirectory(invalidDatabase);
            var failed = false;
            try { new SqliteProductionRecordStore(invalidDatabase).InitializeAsync().GetAwaiter().GetResult(); }
            catch { failed = true; }
            Assert(failed, "数据库不可写时必须明确失败。");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
