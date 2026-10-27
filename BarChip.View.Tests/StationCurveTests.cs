using System.IO;
using System.Windows.Controls;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Services;
using BarChip.View.Store;
using BarChip.View.ViewModels;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static PlotTypeConfigurationService TestPlotStore(AppContext context)
    {
        context.InitParam.GetAwaiter().GetResult();
        if (context.Condition!.StationConditions.Count == 0)
            context.Condition.StationConditions.Add(new StationCondition { Id = Guid.NewGuid() });
        return context.GetPlotTypes(context.Condition.StationConditions[0].Id);
    }

    private static CurvilinearViewModel CreateCurveEditor(AppContext context, FlowEditorServices? services = null)
    {
        TestPlotStore(context);
        var editor = new CurvilinearViewModel(context, services);
        NavigateCurve(editor, context.Condition!.StationConditions[0].Id);
        return editor;
    }

    private static void NavigateCurve(CurvilinearViewModel editor, Guid stationId)
    {
        var navigation = new NavigationContext(null!, new Uri("CurvilinearView", UriKind.Relative));
        navigation.Parameters.Add(StationNavigation.StationId, stationId);
        editor.OnNavigatedTo(navigation);
    }

    private static void TestStationCurveIsolation()
    {
        WithPlotFile(path =>
        {
            var context = new AppContext(path);
            var editor = CreateCurveEditor(context);
            var a = editor.Station!;
            var b = new StationCondition { Id = Guid.NewGuid() };
            context.Condition!.StationConditions.Add(b);
            var root = new Grid();
            CreatePlotDraft(editor, "LIV");
            var draftA = editor.SelectedType!;
            draftA.Name = "A 草稿";
            NavigateCurve(editor, b.Id);
            Assert(editor.Types.Count == 0, "B 工位显示了 A 草稿。");
            CreatePlotDraft(editor, "LIV"); editor.SelectedType!.Name = "B 草稿";
            NavigateCurve(editor, a.Id);
            Assert(ReferenceEquals(editor.SelectedType, draftA), "切换工位丢失草稿对象。");
            Complete(context.SaveUnsavedModelChangesAsync, root);
            Assert(!editor.HasUnsavedChanges && context.GetPlotTypes(a.Id).GetAll().Single().Name == "A 草稿"
                && context.GetPlotTypes(b.Id).GetAll().Single().Name == "B 草稿", "统一保存没有分别提交各工位草稿。");
            var reopened = new AppContext(path); reopened.InitParam.GetAwaiter().GetResult();
            Assert(reopened.GetPlotTypes(a.Id).GetAll().Single().Name == "A 草稿"
                && reopened.GetPlotTypes(b.Id).GetAll().Single().Name == "B 草稿", "重启未恢复各工位曲线。");
            draftA.Name = "保存失败草稿";
            using (var locked = new FileStream(StationPlotConfigurationStore.StorageKey(path + "-plot-types"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Complete(() => editor.SaveCommand.ExecuteAsync(null), root);
            Assert(draftA.IsDirty && editor.ErrorMessage.Length > 0 && context.GetPlotTypes(a.Id).GetAll().Single().Name == "A 草稿",
                "保存失败丢失草稿或污染生效配置。");
            editor.ConfirmDiscardCommand.Execute(null);
            var serviceB = context.GetPlotTypes(b.Id);
            NavigateCurve(editor, b.Id); editor.SelectedType!.Name = "待删除草稿";
            context.RemoveStation(b);
            Assert(editor.Station is null && !editor.CanEdit && !editor.HasUnsavedChanges, "删除工位未清理曲线草稿。");
            AssertThrows<InvalidOperationException>(() => Complete(() => serviceB.SaveAsync(serviceB.GetAll().Single() with { Name = "失效提交" }), root));
            AssertThrows<InvalidDataException>(() => editor.OnNavigatedTo(new NavigationContext(null!, new Uri("CurvilinearView", UriKind.Relative))));
        });
    }

    private static void TestStationCurveRuntime()
    {
        WithPlotFile(path =>
        {
            var context = new AppContext(path) { Condition = OperationConfiguration(2, 1) };
            context.InitParam.GetAwaiter().GetResult();
            var ids = context.Condition.StationConditions.Select(s => s.Id).ToArray();
            var a = context.GetPlotTypes(ids[0]); var b = context.GetPlotTypes(ids[1]);
            var definition = PlotTestFixtures.Create("same-id", "同名曲线", "SPECTRUM") with { ActionIds = ["builtin.osa"] };
            a.SaveAsync(definition).GetAwaiter().GetResult();
            b.SaveAsync(definition with { Title = "B 独立坐标" }).GetAwaiter().GetResult();
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var page = new OperationViewModel(context, new OperationTestFactory(), hardware);
            var root = new Grid(); Complete(() => page.LoadedCommand.ExecuteAsync(null), root);
            Assert(ReferenceEquals(page.Stations[0].Charts.Single().PlotTypes, a)
                && ReferenceEquals(page.Stations[1].Charts.Single().PlotTypes, b), "首页图表共用了跨工位曲线库。");
            foreach (var station in page.Stations) page.PinStationCommand.Execute(station);
            page.ComparisonKind = "same-id"; page.DetailTab = 2;
            Assert(page.Charts.Count == 2 && page.Charts[0].ConfigurationSnapshot!.Title != page.Charts[1].ConfigurationSnapshot!.Title
                && !ReferenceEquals(page.Charts[0].PlotTypes, page.Charts[1].PlotTypes), "对比图混用了同 ID 的工位配置。");
            var historical = page.Stations[0].Charts.Single().Copy();
            historical.HistoricalConfiguration = historical.ConfigurationSnapshot;
            Complete(() => a.SaveAsync(a.GetAll().Single() with { Title = "A 更新坐标" }), root);
            Assert(page.Stations[0].Charts.Single().ConfigurationSnapshot!.Title == "A 更新坐标"
                && page.Stations[1].Charts.Single().ConfigurationSnapshot!.Title == "B 独立坐标"
                && historical.HistoricalConfiguration!.Title == definition.Title, "实时更新污染其他工位或历史快照。");
            File.Delete(path + "-hardware");
        });
    }

    private static void TestStationCurveMigrationAndCopy()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bar-station-curves-" + Guid.NewGuid().ToString("N"));
        try
        {
            var legacy = Path.Combine(folder, "legacy"); Directory.CreateDirectory(legacy);
            var condition = new ProcessCondition();
            condition.StationConditions.Add(new StationCondition()); condition.StationConditions.Add(new StationCondition());
            // Legacy stations have no IDs; migration must persist stable identities before splitting curves.
            File.WriteAllText(Path.Combine(legacy, "Param"), Newtonsoft.Json.JsonConvert.SerializeObject(condition));
            var original = new PlotTypeConfigurationService(Path.Combine(legacy, "PlotTypes"));
            original.SaveAsync(PlotTestFixtures.Create("same-id", "原曲线", "LIV") with { ActionIds = ["builtin.liv"] }).GetAwaiter().GetResult();
            var store = new TestModelStore(Path.Combine(folder, "models"), legacy);
            var context = new AppContext("Param", modelStore: store); context.InitParam.GetAwaiter().GetResult();
            var ids = context.Condition!.StationConditions.Select(s => s.Id).ToArray();
            var a = context.GetPlotTypes(ids[0]); var b = context.GetPlotTypes(ids[1]);
            a.SaveAsync(a.GetAll().Single() with { Name = "A 独立修改" }).GetAwaiter().GetResult();
            Assert(b.GetAll().Single().Name == "原曲线", "旧公共曲线迁移后仍共用数据。");
            var c = new StationCondition { Id = Guid.NewGuid() }; context.Condition.StationConditions.Add(c);
            context.SaveAsync().GetAwaiter().GetResult();
            var package = store.LoadAsync(context.ActiveModel!.Id).GetAwaiter().GetResult();
            Assert(package.StationPlots.Read(c.Id).Types.Length == 0, "新工位继承旧公共配置。");
            var copied = store.CreateAsync("曲线复制", "CURVES", package.Info.Id, ModelCopyModule.Plots).GetAwaiter().GetResult();
            Assert(copied.Condition.StationConditions.Count == 3 && copied.Condition.StationConditions.All(s => !ids.Contains(s.Id)), "复制曲线没有自动复制工位并重建身份。");
            Assert(copied.StationPlots.Read(copied.Condition.StationConditions[0].Id).Types.Single().Name == "A 独立修改"
                && copied.StationPlots.Read(copied.Condition.StationConditions[1].Id).Types.Single().Name == "原曲线", "型号复制未按工位映射曲线。");
            context.SwitchModelAsync(copied.Info.Id).GetAwaiter().GetResult();
            AssertThrows<InvalidOperationException>(() => a.SaveAsync(a.GetAll().Single() with { Name = "过期型号" }).GetAwaiter().GetResult());
            var target = context.GetPlotTypes(copied.Condition.StationConditions[0].Id);
            target.SaveAsync(target.GetAll().Single() with { Name = "复制后修改" }).GetAwaiter().GetResult();
            Assert(store.LoadAsync(package.Info.Id).GetAwaiter().GetResult().StationPlots.Read(ids[0]).Types.Single().Name == "A 独立修改", "修改复制型号污染了来源型号。");
            var editor = CreateCurveEditor(context);
            editor.SelectedType!.Name = "切换失败保留草稿";
            var draft = editor.SelectedType;
            var failing = new TemplateFailingDraft(); context.RegisterModelDraft(failing);
            var root = new Grid();
            AssertThrows<InvalidOperationException>(() => Complete(() => context.SwitchModelAsync(package.Info.Id), root));
            Assert(context.ActiveModel!.Id == copied.Info.Id && ReferenceEquals(editor.SelectedType, draft)
                && editor.HasUnsavedChanges && ReferenceEquals(editor.Store, target), "切换失败丢失工位曲线草稿或存储作用域。");
            GC.KeepAlive(failing);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
