using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BarChip.Common.Models;
using BarChip.Common.Enums;
using BarChip.Language;
using BarChip.View.Conditions;
using BarChip.View.Services;
using BarChip.View.Store;
using BarChip.View.Uc;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Newtonsoft.Json;
using Prism.Regions;
using BarChip.View.Constant;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void WithCalibrationFiles(Action<string> action)
    {
        var parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        var folder = Path.GetFullPath(Path.Combine(parent, "BarChip-calibration-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(folder);
        try { action(Path.Combine(folder, "Param")); }
        finally
        {
            if (Path.GetDirectoryName(folder) != parent || !Path.GetFileName(folder).StartsWith("BarChip-calibration-", StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid calibration test cleanup path.");
            Directory.Delete(folder, true);
        }
    }
    private static ConditionBaseItem CalibrationPoint(int index) => new SingleConditionWithIth
    {
        Name = $"P{index + 1:00}", Value = 50 + index * 25, AddFunItem = new() { AddMode = FuncAddMode.SpecifiedCur }
    };
    private static void CalibrationWorkbenchPreview(CalibrationView view, string name)
    {
        var directory = Environment.GetEnvironmentVariable("BAR_FLOW_PREVIEW_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        var width = (int)view.ActualWidth; var height = (int)view.ActualHeight;
        var scroll = (ScrollViewer)view.FindName("WorkbenchScroll");
        try
        {
            scroll.ScrollToTop();
            PlotLayout(view, width, (int)Math.Ceiling(((FrameworkElement)scroll.Content).ActualHeight) + 140);
            var panel = (FrameworkElement)view.FindName("WorkbenchPanel");
            var origin = panel.TransformToAncestor(view).Transform(new Point());
            var bitmap = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(view);
            var crop = new CroppedBitmap(bitmap, new Int32Rect((int)origin.X, (int)origin.Y, (int)panel.ActualWidth, (int)panel.ActualHeight));
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(crop));
            Directory.CreateDirectory(directory);
            using var output = File.Create(Path.Combine(directory, name)); encoder.Save(output);
        }
        finally { PlotLayout(view, width, height); }
    }
    private static AppContext CalibrationContext(string path, int count = 8)
    {
        var context = new AppContext(path) { Condition = new() };
        var pointCounts = new[] { 3, 1, 7, 0, 2, 5, 4, 2 };
        for (var i = 0; i < count; i++)
        {
            var station = new StationCondition
            {
                Info = new() { Index = i, Description = $"工位 {i + 1:00}", Prefix = $"ST-{i + 1:00}" },
                Calibration = new() { FrontCoefficient = 1.46 + i * .003, BackCoefficient = 1.5 + i * .002, VoltageCoefficient = 1.01 }
            };
            for (var p = 0; p < pointCounts[i % pointCounts.Length]; p++) station.SpectralCondition!.ConditionItems.Add(CalibrationPoint(p));
            context.Condition.StationConditions.Add(station);
        }
        context.InitParam.GetAwaiter().GetResult(); return context;
    }
    private static void TestCalibrationDrafts()
    {
        WithCalibrationFiles(path =>
        {
            var context = CalibrationContext(path); var page = new CalibrationViewModel(context);
            page.InitializeAsync().GetAwaiter().GetResult();
            var first = page.SelectedStation!;
            first.Wavelengths[2].Offset.Text = "-0.25";
            Assert(first.IsDirty && context.HasUnsavedModelChanges && first.Station.Calibration.WavelengthOffsets[first.Wavelengths[2].PointId] == 0, "Draft leaked into saved station.");
            page.SelectedStation = page.Stations[1]; Assert(page.SelectedStation.Wavelengths.Single().Offset.Value == 0, "Draft leaked across stations.");
            page.SelectedStation = first; Assert(first.Wavelengths[2].Offset.Value == -.25, "Switching discarded draft.");
            first.Number("FrontCoefficient").Text = "NaN"; Assert(first.Validate() == "CalInvalidNumber", "Non-finite coefficient accepted.");
            first.Revert();
            foreach (var row in first.Measurements) { row.Measured.Text = "2"; row.Standard.Text = "3"; }
            page.GenerateCommand.Execute(null);
            Assert(first.Measurements.All(m => m.Coefficient.Value == 1.5) && first.Station.Calibration.FrontCoefficient == 1.46, "Generation did not stay in draft.");
            Assert(CalibrationPlot.RelativeError(first, first.Measurements[0]) is { After: 0 }, "Comparison chart did not use generated factor.");
            first.Mode = CalibrationMode.Pulse;
            Assert(first.Measurements.All(m => m.Measured.Value is null), "Changed conditions retained stale readings.");
            Assert(first.ActiveConditions.Any(n => n.Key == "PulseWidth") && first.ActiveConditions.All(n => n.Key != "BufferTime"), "Active timing fields do not match mode.");
            first.Number("PulseWidth").Text = "300"; Assert(first.Validate() == "CalPulseRange", "Invalid pulse timing accepted.");
            first.Number("PulseWidth").Text = "invalid"; first.Mode = CalibrationMode.Continuous;
            Assert(first.Validate() is null && first.Snapshot().PulseWidth == first.Saved.PulseWidth, "Hidden pulse field blocked continuous mode or replaced its saved value.");
            first.Revert(); page.Search = "ST-03"; Assert(page.StationsView.Cast<object>().Count() == 1, "Search did not refresh.");
            page.Search = "missing"; Assert(!page.HasVisibleStations, "Empty search not reflected."); page.Search = "";
            context.Condition!.StationConditions.Add(new() { Id = Guid.NewGuid(), Info = new() { Description = "New station" } });
            Assert(page.Stations.Count == 9, "Station addition not synchronized.");
            context.RemoveStation(first.Station); Assert(page.Stations.Count == 8 && page.SelectedStation != first, "Removed station remains selected.");
            context.Condition.StationConditions.Clear(); Assert(!page.HasStations && !page.ShowWorkbench, "Empty stations retained workbench.");
            var old = JsonConvert.DeserializeObject<ProcessCondition>("{\"StationConditions\":[{\"Calibration\":null}]}")!;
            old.NormalizeStations(); Assert(old.StationConditions[0].Calibration.FrontCoefficient == 1, "Legacy calibration defaults missing.");
        });
    }
    private static void TestCalibrationPersistence()
    {
        WithCalibrationFiles(path =>
        {
            var context = CalibrationContext(path); var page = new CalibrationViewModel(context); page.InitializeAsync().GetAwaiter().GetResult();
            var first = page.Stations[0]; var pointId = first.Wavelengths[1].PointId;
            first.Wavelengths[1].Offset.Text = "-0.12";
            page.Stations[1].Number("ResistanceOffset").Text = "0.3";
            Complete(page.SavePendingAsync, new Border());
            Assert(!page.HasUnsavedChanges && first.Saved.SavedAt.HasValue, "Save did not accept drafts.");
            var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
            Assert(restored.Condition!.StationConditions[0].Calibration.WavelengthOffsets[pointId] == -.12 &&
                restored.Condition.StationConditions[1].Calibration.ResistanceOffset == .3, "Calibration did not round trip.");
            first.Wavelengths[1].Offset.Text = "0.5";
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Complete(() => page.SaveCommand.ExecuteAsync(null), new Border());
            Assert(first.IsDirty && first.Station.Calibration.WavelengthOffsets[pointId] == -.12 && page.IsError, "Failed save lost draft or changed saved parameters.");
            Complete(() => page.SaveCommand.ExecuteAsync(null), new Border());
            Assert(!first.IsDirty && first.Saved.WavelengthOffsets[pointId] == .5, "Retry did not save retained draft.");
            var culture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                using var localized = new CalibrationStationEditor(first.Station, () => { });
                localized.Wavelengths[1].Offset.Text = "-0,75";
                Assert(localized.Wavelengths[1].Offset.Value == -.75 && localized.Validate() is null, "Localized decimal input rejected.");
            }
            finally { CultureInfo.CurrentCulture = culture; }
        });
    }
    private static void TestCalibrationSpectralPoints()
    {
        WithCalibrationFiles(path =>
        {
            var context = CalibrationContext(path); var station = context.Condition!.StationConditions[0];
            station.Calibration = JsonConvert.DeserializeObject<CalibrationCondition>("{\"Wavelength1\":0.11,\"Wavelength2\":-0.22,\"Wavelength3\":0.33,\"Wavelength4\":0.44,\"Wavelength5\":0.55}")!;
            context.Condition.NormalizeStations();
            var points = station.SpectralCondition!.ConditionItems;
            Assert(station.Calibration.WavelengthOffsets.Count == 3 && station.Calibration.WavelengthOffsets[points[1].PointId] == -.22, "Legacy slots did not migrate to configured point IDs.");
            Assert(!JsonConvert.SerializeObject(station.Calibration).Contains("\"Wavelength1\""), "New persistence still writes fixed slots.");
            var clone = station.Calibration.Clone(); clone.WavelengthOffsets[points[0].PointId] = 9;
            Assert(station.Calibration.WavelengthOffsets[points[0].PointId] == .11, "Calibration clone shares offset dictionary.");
            var page = new CalibrationViewModel(context); page.InitializeAsync().GetAwaiter().GetResult(); var editor = page.SelectedStation!;
            Assert(page.Stations.Select(s => s.Wavelengths.Count).SequenceEqual(new[] { 3, 1, 7, 0, 2, 5, 4, 2 }), "Offsets did not follow each station's actual point count.");
            var point = points[0]; var field = editor.Wavelengths[0]; field.Offset.Text = "0.81";
            points.Move(0, 2);
            Assert(ReferenceEquals(editor.Wavelengths[2], field) && editor.Wavelengths[2].Offset.Value == .81 && editor[2] == "0.11", "Reorder moved the wrong draft or saved offset.");
            point.Name = "Renamed"; ((CustomConditionItem)point).Value = 125;
            Assert(field.Name == "Renamed" && field.ConditionText.Contains("125"), "Point metadata not refreshed.");
            var replacement = CalibrationPoint(4); replacement.PointId = point.PointId;
            points[2] = replacement;
            Assert(ReferenceEquals(editor.Wavelengths[2], field) && field.Offset.Value == .81 && ReferenceEquals(field.Point, replacement), "Same-ID object replacement lost draft.");
            while (points.Count < 12) points.Add(CalibrationPoint(points.Count));
            Assert(editor.Wavelengths.Count == 12 && page.WavelengthColumnCount == 12 && editor.Wavelengths[11].Offset.Value == 0, "Point count is still capped or new offsets not zero.");
            var removedId = points[1].PointId; points.RemoveAt(1);
            Assert(!editor.Snapshot().WavelengthOffsets.ContainsKey(removedId) && editor.Wavelengths.All(w => w.PointId != removedId), "Deleted point retained an active offset.");
            Complete(page.SavePendingAsync, new Border());
            Assert(station.Calibration.WavelengthOffsets[point.PointId] == .81, "Saved offset not keyed by point ID.");
            station.SpectralCondition.ConditionItems = new ObservableCollection<ConditionBaseItem> { replacement };
            context.NotifyStationConfigurationChanged(station.Id);
            Assert(editor.Wavelengths.Count == 1 && editor.Wavelengths[0].Offset.Value == .81, "Replaced spectral collection did not synchronize.");
            station.SpectralCondition = null; context.NotifyStationConfigurationChanged(station.Id);
            Assert(editor.Wavelengths.Count == 0 && !editor.HasWavelengths, "Null spectral configuration left fixed rows.");
        });
    }
    private static void TestCalibrationModelLifecycle()
    {
        WithCalibrationFiles(path =>
        {
            var folder = Path.GetDirectoryName(path)!;
            var store = new TestModelStore(Path.Combine(folder, "models"), Path.Combine(folder, "legacy"));
            var package = store.InitializeAsync().GetAwaiter().GetResult();
            store.SaveConditionAsync(package.Info.Id, CalibrationContext(path).Condition!).GetAwaiter().GetResult();
            var other = store.CreateAsync("Other", "OTHER", package.Info.Id, ModelCopyModule.Stations | ModelCopyModule.Spectrum).GetAwaiter().GetResult();
            var context = new AppContext(path + "-scoped", enableModels: true, modelStore: store);
            context.InitParam.GetAwaiter().GetResult(); var page = new CalibrationViewModel(context); page.InitializeAsync().GetAwaiter().GetResult();
            page.SelectedStation!.Wavelengths[0].Offset.Text = "0.42";
            Complete(context.SaveUnsavedModelChangesAsync, new Border());
            Complete(() => context.SwitchModelAsync(other.Info.Id), new Border());
            Assert(page.SelectedStation!.Wavelengths[0].Offset.Value == 0 && !page.HasUnsavedChanges, "Calibration leaked into another model.");
            Complete(() => context.SwitchModelAsync(package.Info.Id), new Border());
            Assert(page.SelectedStation!.Wavelengths[0].Offset.Value == .42, "Saved model calibration was not restored.");
        });
    }
    private static void TestCalibrationView()
    {
        WithCalibrationFiles(path =>
        {
            var trace = PresentationTraceSources.DataBindingSource; var level = trace.Switch.Level;
            using var errors = new BindingErrors(); trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
            try
            {
                LangService.Instance.SwitchLang("zh-CN");
                var context = CalibrationContext(path); var page = new CalibrationViewModel(context); page.InitializeAsync().GetAwaiter().GetResult();
                var view = new CalibrationView { DataContext = page }; using var host = ThemeHost(view);
                var theme = new ThemeService(path + "-theme"); Complete(theme.InitializeAsync, view); PlotLayout(view, 1680, 960);
                var grid = (DataGrid)view.FindName("StationGrid"); var scroll = (ScrollViewer)view.FindName("WorkbenchScroll");
                Assert(grid.Items.Count == 8 && grid.FrozenColumnCount == 1 && grid.GridLinesVisibility == DataGridGridLinesVisibility.None, "Station matrix incorrect.");
                Assert(!Descendants<TabControl>(view).Any() && !Descendants<Button>(view).Any(b => b.Content?.ToString() == "还原"), "Removed tabs or reset button remain.");
                var titles = new[] { "ChargeSectionTitle", "DataSectionTitle", "CompensationSectionTitle" }.Select(n => ((FrameworkElement)view.FindName(n)).TransformToAncestor(view).Transform(new Point()).Y).ToArray();
                Assert(titles[0] < titles[1] && titles[1] < titles[2], "Sections are not in the requested order.");
                var input = Descendants<TextBox>((ItemsControl)view.FindName("ChargeFields")).Single(t => t.DataContext is CalibrationNumber { Key: "Current" });
                input.SetCurrentValue(TextBox.TextProperty, "250"); PlotLayout(view, 1680, 960);
                var timing = (CalibrationPlot)view.FindName("TimingChart"); var deviation = (CalibrationPlot)view.FindName("DeviationChart"); var waves = (CalibrationPlot)view.FindName("WavelengthChart");
                Assert(page.SelectedStation!.Current.Value == 250 && timing.RenderedPointCount > 0 && deviation.RenderedPointCount == 0, "Chart shows synthetic readings or ignores timing.");
                page.SelectedStation.Mode = CalibrationMode.Pulse; PlotLayout(view, 1680, 960);
                Assert(timing.RenderedPointCount > 4, "Pulse preview did not react to mode.");
                foreach (var row in page.SelectedStation.Measurements) { row.Measured.Text = "2"; row.Standard.Text = "3"; }
                page.SelectedStation.Wavelengths[0].Offset.Text = "0.12"; page.SelectedStation.Wavelengths[1].Offset.Text = "-0.08";
                page.GenerateCommand.Execute(null); PlotLayout(view, 1680, 960);
                deviation.BringIntoView(); PlotLayout(view, 1680, 960);
                Assert(deviation.RenderedPointCount == 6, "Comparison chart missing measured pairs.");
                waves.BringIntoView(); PlotLayout(view, 1680, 960);
                Assert(waves.RenderedPointCount == 3, "Wavelength chart does not match actual points.");
                CalibrationWorkbenchPreview(view, "calibration-workbench-full.png");
                scroll.ScrollToTop(); PlotLayout(view, 1680, 960); OperationPreview(view, "calibration-dark-1680.png");
                Assert(grid.Columns.Count(c => c.Visibility == Visibility.Visible) == 6, "Unexpected key columns.");
                page.SetRangeCommand.Execute("All"); PlotLayout(view, 1680, 960);
                Assert(grid.Columns.Count(c => c.Visibility == Visibility.Visible) == 8 + 7 && !((Border)view.FindName("WorkbenchPanel")).IsVisible, "Dynamic expansion failed.");
                OperationPreview(view, "calibration-all-1680.png");
                page.ToggleWorkbenchCommand.Execute(null); PlotLayout(view, 1200, 720);
                var station = page.SelectedStation;
                foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
                {
                    Complete(() => theme.SetThemeAsync(mode), view); PlotLayout(view, 1200, 720);
                    input = Descendants<TextBox>((ItemsControl)view.FindName("ChargeFields")).Single(t => t.DataContext is CalibrationNumber { Key: "Current" });
                    AssertColor(input.Background, mode == ThemeMode.Dark ? "#303030" : "#E9ECF0", "Calibration input theme");
                    Assert(input.BorderThickness == new Thickness(0) && input.Text == "250", "Theme lost input or introduced borders.");
                    OperationPreview(view, "calibration-" + mode.ToString().ToLowerInvariant() + "-1200.png");
                }
                LangService.Instance.SwitchLang("en-US"); PlotLayout(view, 1680, 960);
                Assert(((Button)view.FindName("SaveCalibrationButton")).Content?.ToString() == "Save", "Button language stale.");
                Assert(Descendants<TextBlock>(view).Any(t => t.Text == "Compensation") && Descendants<TextBlock>(view).Any(t => t.Text == "Unsaved"), "Dynamic resources did not switch.");
                Assert(ReferenceEquals(station, page.SelectedStation), "Language switch lost editor.");
                OperationPreview(view, "calibration-en-1680.png"); CalibrationWorkbenchPreview(view, "calibration-workbench-en-full.png");
                PlotLayout(view, 800, 800); Assert(Grid.GetRow((Border)view.FindName("WorkbenchPanel")) == 2, "Narrow screen did not stack.");
                LangService.Instance.SwitchLang("zh-CN"); Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view); PlotLayout(view, 800, 800);
                OperationPreview(view, "calibration-stacked-800.png");
                page.SelectedStation = page.Stations[3]; PlotLayout(view, 1200, 720);
                Assert(((ItemsControl)view.FindName("WavelengthRows")).Items.Count == 0 && !waves.IsVisible, "Zero-point station retains wavelength UI.");
                page.SelectedStation = page.Stations[2]; PlotLayout(view, 1200, 720);
                Assert(((ItemsControl)view.FindName("WavelengthRows")).Items.Count == 7, "Station switching retains another station's point count.");
                for (var i = 8; i < 32; i++) context.Condition!.StationConditions.Add(new() { Id = Guid.NewGuid(), Info = new() { Description = "Station " + i, Index = i } });
                PlotLayout(view, 1200, 720); Assert(grid.Items.Count == 32, "Variable station count not reflected.");
                context.Condition!.StationConditions.Clear(); PlotLayout(view, 1200, 720);
                Assert(!((Border)view.FindName("WorkbenchPanel")).IsVisible && page.WavelengthColumnCount == 0, "Empty stations retained workbench or columns.");
                Assert(errors.Messages.Count == 0, string.Join("\n", errors.Messages.Take(20)));
            }
            finally { trace.Listeners.Remove(errors); trace.Switch.Level = level; LangService.Instance.SwitchLang("zh-CN"); }
        });
    }
    private static void TestCalibrationNavigation()
    {
        WithCalibrationFiles(path =>
        {
            var context = CalibrationContext(path);
            using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
            var bootstrapper = new NavigationBootstrapper(context, hardware); bootstrapper.Run();
            try
            {
                var manager = bootstrapper.Manager; var root = new ContentControl();
                RegionManager.SetRegionManager(root, manager); RegionManager.SetRegionName(root, RegionConstant.MainRegion);
                using var host = ThemeHost(root); RegionManager.UpdateRegions();
                Request(manager, RegionConstant.MainRegion, nameof(CalibrationView)); PlotLayout(root);
                var view = (CalibrationView)manager.Regions[RegionConstant.MainRegion].ActiveViews.Single(); var page = (CalibrationViewModel)view.DataContext;
                Assert(page.Stations.Count == 8, "Navigation did not load real stations.");
                var pointId = page.SelectedStation!.Wavelengths[0].PointId; page.SelectedStation.Wavelengths[0].Offset.Text = "0.27";
                Request(manager, RegionConstant.MainRegion, nameof(TestSettingView)); PlotLayout(root);
                context.Condition!.StationConditions[0].SpectralCondition!.ConditionItems.Add(CalibrationPoint(3));
                Request(manager, RegionConstant.MainRegion, nameof(CalibrationView)); PlotLayout(root);
                var returned = (CalibrationView)manager.Regions[RegionConstant.MainRegion].ActiveViews.Single();
                Assert(ReferenceEquals(returned.DataContext, page) && page.SelectedStation.Wavelengths[0].Offset.Value == .27 && page.SelectedStation.Wavelengths.Count == 4, "Returning lost draft or new spectral point.");
                Complete(() => page.SaveCommand.ExecuteAsync(null), root);
                Assert(context.Condition.StationConditions[0].Calibration.WavelengthOffsets[pointId] == .27, "Navigation save did not update station.");
            }
            finally { Prism.Ioc.ContainerLocator.ResetContainer(); }
        });
    }
}
