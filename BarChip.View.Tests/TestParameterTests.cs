using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using BarChip.Share.Uc;
using BarChip.View.Conditions;
using BarChip.View.Constant;
using BarChip.View.Services;
using BarChip.View.Uc;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Prism.Ioc;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;
using NumericUpDown = HandyControl.Controls.NumericUpDown;

namespace BarChip.View.Tests;

internal static partial class Program
{
   private static void TestParameterWorkspace() => TestParameterWorkspace(false);

   private static void TestInstrumentRanges() => TestParameterWorkspace(true);
   private static bool HasRange(object? candidate, double value, string unit) => candidate is InstrumentRange range && range.Value == value && range.Unit == unit;

   private static void TestParameterWorkspace(bool conditionOnly)
   {
      FlowResources();
      BarChip.Language.LangService.Instance.SwitchLang("zh-CN");
      WithParameterFile(path =>
      {
         var context = new AppContext(path) { Condition = new ProcessCondition() };
         using var hardware = new HardwareService(path + "-hardware", new HardwareTestFactory());
         var bootstrapper = new NavigationBootstrapper(context, hardware); bootstrapper.Run();
         var manager = bootstrapper.Manager;
         var root = new ContentControl(); root.SetResourceReference(Control.BackgroundProperty, "AppBackgroundBrush");
         RegionManager.SetRegionManager(root, manager); RegionManager.SetRegionName(root, RegionConstant.MainRegion);
         using var host = ThemeHost(root);
         var errors = new BindingErrors(); var trace = PresentationTraceSources.DataBindingSource;
         var level = trace.Switch.Level; trace.Switch.Level = SourceLevels.Warning; trace.Listeners.Add(errors);
         var theme = new ThemeService(path + "-theme");
         void Arrange(int width = 1920, int height = 1080)
         {
            var window = Window.GetWindow(root); window.Width = width + 32; window.Height = height + 32;
            root.Width = width; root.Height = height;
            root.Measure(new Size(width, height)); root.Arrange(new Rect(0, 0, width, height)); root.UpdateLayout();
            var frame = new DispatcherFrame(); root.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame); root.UpdateLayout();
         }
         void Shot(string name)
         {
            var directory = Environment.GetEnvironmentVariable("BAR_PARAMETER_PREVIEW_DIR");
            if (string.IsNullOrWhiteSpace(directory)) return;
            Directory.CreateDirectory(directory); Render(root, Path.Combine(directory, name + ".png"));
         }
         try
         {
            Request(manager, RegionConstant.MainRegion, nameof(TestSettingView));
            var view = (TestSettingView)ActiveView(manager, RegionConstant.MainRegion);
            var vm = (TestSettingViewModel)view.DataContext;
            Complete(() => vm.LoadedCommand.ExecuteAsync(null), root);
            var source = ValidHardware("左台源表"); var spectrum = ValidHardware("光谱仪 AQ6360"); spectrum.Kind = BarChip.View.Models.HardwareKind.Spectrometer;
            Complete(async () => { await hardware.SaveAsync(source); await hardware.SaveAsync(spectrum); }, root);
            var first = vm.AddStation(new() { Description = "常温", Prefix = "N", SourceMeterId = source.Id, SpectrometerId = spectrum.Id });
            var second = vm.AddStation(new() { Description = "高温", Prefix = "H", Index = 1 });
            vm.AddStation(new() { Description = "工位 3", Prefix = "S", Index = 2 });
            vm.CurrentStation = first; Arrange();
            var page = (TestConditionView)ActiveView(manager, RegionConstant.ConditionRegion);
            var model = (TestConditionViewModel)page.DataContext;
            var legacy = Newtonsoft.Json.JsonConvert.DeserializeObject<LivCondition>("{}")!;
            Assert(legacy.CurrentRange == new InstrumentRange(1, "A") && legacy.IoSamplingDelay == 120 && legacy.IntegrationTime == 50,
               "旧配置未补齐仪表档位和脉冲参数默认值。");
            var currentRange = (ComboBox)page.FindName("CurrentRange");
            Assert(HasRange(currentRange.SelectedItem, 1, "A"), "旧档位没有按物理量匹配型号候选。");
            currentRange.SelectedItem = model.CurrentRanges.Single(r => r.Value == 100 && r.Unit == "mA");
            ((ComboBox)page.FindName("VoltageRange")).SelectedItem = model.VoltageRanges.Single(r => r.Value == 6);
            ((ComboBox)page.FindName("PowerRange")).SelectedItem = model.PowerRanges.Single(r => r.Value == 1 && r.Unit == "mA");
            ((ComboBox)page.FindName("BacklightRange")).SelectedItem = model.BacklightRanges.Single(r => r.Value == 10 && r.Unit == "μA");
            Assert(HasRange(first.LivCondition!.CurrentRange, 100, "mA") && !string.IsNullOrWhiteSpace(first.LivCondition.CurrentRange.RangeId) && vm.HasStationChanges,
               "档位选择未保存为数值和单位对象或未标记修改。");
            foreach (var name in new[] { "IoSamplingDelay", "VfSamplingDelay", "PoSamplingDelay", "ImSamplingDelay", "IntegrationTime" })
               ((NumericUpDown)page.FindName(name)).SetCurrentValue(NumericUpDown.ValueProperty, 75d);
            var end = (NumericUpDown)page.FindName("EndCurrent"); end.SetCurrentValue(NumericUpDown.ValueProperty, 160d);
            Assert(first.LivCondition!.EndCurrent == 160 && vm.HasStationChanges, "LD 编辑未写入工位或未标记修改。");
            var mode = (ComboBox)page.FindName("TimingMode"); mode.SelectedIndex = 1; Arrange();
            Assert(!((NumericUpDown)page.FindName("PulseWidth")).IsEnabled && ((NumericUpDown)page.FindName("ContinuousPeriod")).IsEnabled, "时序模式未联动。");
            mode.SelectedIndex = 0;
            var card = (Border)page.FindName("LdModule");
            foreach (var size in new[] { (1920,1080), (1366,768), (1200,800) })
            {
               Arrange(size.Item1, size.Item2);
               Assert(card.ActualWidth == 560 && card.ActualHeight <= 250, "LD 模块没有保持紧凑双列布局。");
               foreach (var input in Descendants<NumericUpDown>(card))
               {
                  var bounds = input.TransformToAncestor(root).TransformBounds(new Rect(input.RenderSize));
                  Assert(bounds.Right <= root.ActualWidth && bounds.Bottom < root.ActualHeight, "LD 字段超出窗口。");
                  Assert(input.BorderThickness == new Thickness(0), "LD 输入不应增加选中描边。");
               }
               Shot($"parameters-wpf-{size.Item1}");
            }
            Arrange();
            var search = (TextBox)view.FindName("StationSearch"); search.Text = "高温"; Arrange();
            var stations = (ListBox)view.FindName("StationList");
            Assert(((ListBoxItem)stations.ItemContainerGenerator.ContainerFromIndex(0)).Visibility == Visibility.Collapsed && ReferenceEquals(vm.CurrentStation, first), "搜索不能重置选中的工位。");
            search.Clear(); vm.CurrentStation = second; Arrange();
            Assert(model.Parameters!.EndCurrent == 0, "LD 参数串用了其他工位。");
            Assert(currentRange.SelectedItem is null && model.Parameters.CurrentRange is null && model.Parameters.IoSamplingDelay == 120,
               "未绑定源表的工位残留档位或串用了其他工位参数。");
            end.SetCurrentValue(NumericUpDown.ValueProperty, 200d); vm.CurrentStation = first; Arrange();
            Assert(end.Value == 160, "切换工位没有保留 LD 草稿。");
            Assert(HasRange(currentRange.SelectedItem, 100, "mA"), "切换工位丢失档位草稿。");
            Complete(vm.SaveParametersAsync, root);
            var restored = new AppContext(path); restored.InitParam.GetAwaiter().GetResult();
            Assert(restored.Condition!.StationConditions[0].LivCondition!.EndCurrent == 160 && restored.Condition.StationConditions[1].LivCondition!.EndCurrent == 200, "统一保存没有恢复各工位 LD 参数。");
            Assert(!vm.HasStationChanges, "成功保存后仍显示未保存。");
            var savedLiv = restored.Condition.StationConditions[0].LivCondition!;
            Assert(HasRange(savedLiv.CurrentRange, 100, "mA") && HasRange(savedLiv.VoltageRange, 6, "V") &&
                   HasRange(savedLiv.PowerRange, 1, "mA") && HasRange(savedLiv.BacklightRange, 10, "μA") &&
                   savedLiv.IoSamplingDelay == 75 && savedLiv.VfSamplingDelay == 75 && savedLiv.PoSamplingDelay == 75 &&
                   savedLiv.ImSamplingDelay == 75 && savedLiv.IntegrationTime == 75, "新增参数保存恢复不完整。");
            var rangeJson = Newtonsoft.Json.Linq.JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(savedLiv.CurrentRange));
            Assert((double)rangeJson["value"]! == 100 && (string)rangeJson["unit"]! == "mA" &&
                   (string)rangeJson["ModelId"]! == "keithley.2602b" && !string.IsNullOrWhiteSpace((string?)rangeJson["RangeId"]),
               "档位持久化必须保留单位、型号与稳定档位引用。");
            first.LivCondition = savedLiv;
            vm.CurrentStation = second; vm.CurrentStation = first; Arrange();
            Assert(Equals(currentRange.SelectedItem, savedLiv.CurrentRange), "反序列化后的档位无法恢复下拉选择。");
            ((ToggleButton)page.FindName("PreviewToggle")).IsChecked = true; Arrange(); Shot("parameters-wpf-preview");
            Assert(((LivParameterPreview)page.FindName("TimingPreview")).Parameters == model.Parameters, "预览没有使用当前工位参数。");
            ((ToggleButton)page.FindName("PreviewToggle")).IsChecked = false;
            if (conditionOnly)
            {
               foreach (var themeMode in new[] { ThemeMode.Light, ThemeMode.Dark })
               {
                  Complete(() => theme.SetThemeAsync(themeMode), root); Arrange();
                  AssertRenderedContrast(page, themeMode);
                  Shot($"test-condition-{themeMode.ToString().ToLowerInvariant()}");
               }
               Assert(errors.Messages.Count == 0, "测试条件绑定错误：" + string.Join("\n", errors.Messages.Take(8)));
               return;
            }
            var conditions = (ConditionBaseView)ActiveView(manager, RegionConstant.TestSettingContentRegion);
            var navigation = (ConditionBaseViewModel)conditions.DataContext;
            navigation.CurrentPage = navigation.Items[1]; Arrange();
            var meter = (MeteringConditionView)ActiveView(manager, RegionConstant.ConditionRegion);
            Assert(Descendants<ContainerFrame>(meter).All(c => c.ActualWidth == 420 && c.ActualHeight == 320),
                "原计量卡片尺寸被更改：" + string.Join(", ", Descendants<ContainerFrame>(meter).Select(c => $"{c.ActualWidth}×{c.ActualHeight}")));
            Assert(Descendants<BarChip.View.Uc.UcMetering.Views.IthMeteringView>(meter).Count() == 4, "计量卡片没有全部使用现有编辑控件。");
            foreach (var calculator in ((MeteringConditionViewModel)meter.DataContext).Cards) calculator.AddSectionCommand.Execute(calculator.AddFunItems[0]);
            Arrange();
            Shot("parameters-wpf-metering");
            foreach (var themeMode in new[] { ThemeMode.Light, ThemeMode.Dark })
            {
               Complete(() => theme.SetThemeAsync(themeMode), root); Arrange();
               AssertRenderedContrast(meter, themeMode);
               foreach (var input in Descendants<NumericUpDown>(meter))
                  Assert(input.Template is not null && input.ActualHeight >= 24 && input.BorderThickness == new Thickness(0),
                     "计量输入缺少可见的编辑区域，或仍使用细线框。");
               foreach (var group in Descendants<CustomExpander>(meter))
               {
                  Assert(group.BorderThickness == new Thickness(0), "计量分组仍使用围框。");
                  Assert(!Equals(group.Background, group.FindResource("SectionBrush")), "计量标题和正文未通过底色区分。");
               }
               Shot($"parameters-wpf-metering-{themeMode.ToString().ToLowerInvariant()}");
            }
            navigation.CurrentPage = navigation.Items[2]; Arrange(); Shot("parameters-wpf-spectral");
            navigation.CurrentPage = navigation.Items.Single(i => i.NavigateView == nameof(FlowConfigurationView)); Arrange(); Shot("parameters-wpf-flow");
            navigation.CurrentPage = navigation.Items[0]; Arrange();
            var selected = (ListBoxItem)stations.ItemContainerGenerator.ContainerFromIndex(0);
            var radio = Descendants<RadioButton>(selected).Single();
            AssertColor(radio.Background, "#25364C", "工位选中使用克制的独立底色");
            var tab = Descendants<ListBoxItem>(conditions).First(i => i.IsSelected);
            AssertColor(tab.Background, "#25364C", "页签选中使用独立底色");
            SetControlState(end, typeof(UIElement), "IsKeyboardFocusWithinPropertyKey", true); Arrange();
            Assert(end.BorderThickness == new Thickness(0), "焦点状态新增了边框。");
            AssertColor(end.Background, "#202C3D", "输入焦点底色");
            SetControlState(end, typeof(UIElement), "IsKeyboardFocusWithinPropertyKey", false);
            Complete(() => theme.SetThemeAsync(ThemeMode.Light), root); Arrange(); Shot("parameters-wpf-light");
            AssertRenderedContrast(view, ThemeMode.Light);
            Complete(() => theme.SetThemeAsync(ThemeMode.Dark), root); Arrange();
            first.Info!.Description = new string('长', 60); Arrange(1200,800); Shot("parameters-wpf-long-name");
            vm.CurrentStation = null; Arrange();
            var common = (CommonParamView)ActiveView(manager, RegionConstant.TestSettingContentRegion);
            Assert(Descendants<ContentControl>(common).Any(c => RegionManager.GetRegionName(c) == RegionConstant.CommonParameterRegion),
               "公共参数未显示当前的子导航工作区。"); Shot("parameters-wpf-common");
            Assert(errors.Messages.Count == 0, "测试参数绑定错误：" + string.Join("\n", errors.Messages.Take(8)));
         }
         finally
         {
            Complete(() => theme.SetThemeAsync(ThemeMode.Dark), root);
            trace.Listeners.Remove(errors); trace.Switch.Level = level; host.RootVisual = null;
            RegionManager.SetRegionManager(root, null); ContainerLocator.ResetContainer();
            File.Delete(path + "-theme"); File.Delete(path + "-hardware");
         }
      });
   }
}
