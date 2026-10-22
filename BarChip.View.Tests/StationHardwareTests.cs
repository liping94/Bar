using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using AutoMapper;
using BarChip.View.Constant;
using BarChip.View.Models;
using BarChip.View.Profiles;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;
using Prism.Ioc;
using Prism.Regions;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.Tests;

internal static partial class Program
{
   private static void TestStationHardwareEditor()
   {
      WithParameterFile(path =>
      {
         var factory = new HardwareTestFactory();
         using var hardware = new HardwareService(path, factory);
         var source = ValidHardware("主测试源表");
         var spare = ValidHardware("备用源表");
         spare.Model = "Keithley 2400";
         var spectrum = ValidHardware("光谱分析仪");
         spectrum.Kind = HardwareKind.Spectrometer;
         spectrum.Model = "Yokogawa AQ6360";
         var view = new StationInfoView { VerticalAlignment = VerticalAlignment.Center };
         using var host = ThemeHost(view);
         Complete(async () =>
         {
            foreach (var info in new[] { source, spare, spectrum })
               Assert(await hardware.SaveAsync(info), "准备硬件目录失败。");
            await hardware.ConnectAsync(source.Id);
         }, view);
         var mapper = new MapperConfiguration(c => c.AddProfile<MappingProfile>(), NullLoggerFactory.Instance).CreateMapper();
         var original = new StationInfo { Description = "工位1", Prefix = "A", Index = 0, SourceMeterId = source.Id, SpectrometerId = spectrum.Id };
         using var vm = (StationInfoViewModel)view.DataContext;
         vm.Initialize(mapper.Map<StationInfoBase>(original), hardware);
         var sourceBox = (ComboBox)view.FindName("StationSourceMeter");
         var spectrumBox = (ComboBox)view.FindName("StationSpectrometer");
         var trace = PresentationTraceSources.DataBindingSource;
         var previous = trace.Switch.Level;
         using var errors = new BindingErrors();
         trace.Switch.Level = SourceLevels.Warning;
         trace.Listeners.Add(errors);
         try
         {
            Layout(view);
            Assert(sourceBox.Items.Count == 3 && spectrumBox.Items.Count == 2,
               "下拉列表应按设备类型过滤，并包含未选择项。");
            Assert(((HardwareReferenceViewModel)sourceBox.SelectedItem).Id == source.Id
               && Descendants<TextBlock>(sourceBox).Any(t => t.Text == "已连接"), "选中设备没有反显名称与实时状态。");
            StationSnapshot(view, "station-wpf-editor-dark");
            CheckStationAppearance(view, ThemeMode.Dark);
            sourceBox.IsDropDownOpen = true;
            Layout(view);
            var popup = (Popup)sourceBox.Template.FindName("PART_Popup", sourceBox);
            var popupRoot = (FrameworkElement)popup.Child;
            popupRoot.UpdateLayout();
            Assert(Descendants<TextBlock>(popupRoot).Any(t => t.Text == "已连接")
               && Descendants<TextBlock>(popupRoot).Any(t => t.Text == "未连接"), "每个下拉候选项必须有各自的连接状态。");
            StationSnapshot(popupRoot, "station-wpf-source-options");
            AssertRenderedContrast(popupRoot, ThemeMode.Dark);
            Assert(PressEscape(sourceBox).Handled && !sourceBox.IsDropDownOpen && vm.Result is not null,
               "设备下拉的 Esc 应只关闭列表，不能取消工位编辑。");
            sourceBox.IsDropDownOpen = true;
            Layout(view);

            // 目录保存会替换集合中的配置对象；打开的下拉列表不能丢失当前选择。
            Complete(() => hardware.DisconnectAsync(source.Id), view);
            source.Name = "已改名的主测试源表";
            Complete(async () => Assert(await hardware.SaveAsync(source), "设备改名保存失败。"), view);
            Assert(vm.SourceMeter!.Selected.Id == source.Id && vm.SourceMeter.Selected.Name == source.Name
               && ((HardwareReferenceViewModel)sourceBox.SelectedItem).Id == source.Id, "目录刷新清空了当前硬件选择。");
            factory.Failure = new IOException("测试连接失败");
            Complete(() => hardware.ConnectAsync(source.Id), view);
            Assert(Descendants<TextBlock>(popupRoot).Any(t => t.Text == "连接失败"), "已打开候选项的状态没有更新。");
            sourceBox.SetCurrentValue(Selector.SelectedItemProperty, vm.SourceMeter.Choices.Single(x => x.Id == spare.Id));
            sourceBox.IsDropDownOpen = false;
            ((TextBox)view.FindName("StationName")).Text = "取消的修改";
            vm.CloseCommand.Execute(null);
            Assert(vm.Result is null && original.Description == "工位1" && original.SourceMeterId == source.Id,
               "取消编辑污染了已确认的工位信息。");

            vm.Initialize(mapper.Map<StationInfoBase>(original), hardware);
            Layout(view);
            Complete(async () => Assert(await hardware.DeleteAsync(source.Id), "删除测试设备失败。"), view);
            Assert(vm.SourceMeter!.Selected.Id == source.Id && vm.SourceMeter.Selected.IsMissing,
               "已删除设备必须保留失效引用，不能自动清空或替换。");
            var closed = false;
            vm.CloseAction = () => closed = true;
            vm.SureCommand.Execute(null);
            Assert(!closed && vm.ErrorMessage.Length > 0, "失效硬件应要求重新选择。");
            sourceBox.SetCurrentValue(Selector.SelectedItemProperty, vm.SourceMeter.Choices.Single(x => x.Id == spare.Id));
            spectrumBox.SetCurrentValue(Selector.SelectedItemProperty, vm.Spectrometer!.Choices.Single(x => x.Id is null));
            ((TextBox)view.FindName("StationName")).Text = "  工位1修改  ";
            vm.SureCommand.Execute(null);
            Assert(closed && vm.Result is { Description: "工位1修改", SpectrometerId: null }
               && vm.Result.SourceMeterId == spare.Id && original.SourceMeterId == source.Id,
               "确定未返回独立草稿或未保存选择的硬件 ID。");

            vm.Initialize(new StationInfoBase { Description = "" }, hardware);
            closed = false;
            vm.SureCommand.Execute(null);
            Assert(!closed && vm.ErrorMessage.Length > 0, "空工位名称被确认。");
            vm.Initialize(mapper.Map<StationInfoBase>(original), hardware);
            var theme = new ThemeService(path + ".theme");
            try
            {
               Complete(() => theme.SetThemeAsync(ThemeMode.Light), view);
               StationSnapshot(view, "station-wpf-editor-light");
               AssertColor(sourceBox.Foreground, "#202634", "浅色设备下拉文字");
               CheckStationAppearance(view, ThemeMode.Light);
               sourceBox.IsDropDownOpen = true;
               Layout(view);
               popupRoot.UpdateLayout();
               AssertRenderedContrast(popupRoot, ThemeMode.Light);
               StationSnapshot(popupRoot, "station-wpf-options-light");
               sourceBox.IsDropDownOpen = false;
            }
            finally
            {
               Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view);
               File.Delete(path + ".theme");
            }
            Assert(errors.Messages.Count == 0, "工位编辑绑定错误：" + string.Join("\n", errors.Messages.Take(8)));
         }
         finally { sourceBox.IsDropDownOpen = false; trace.Listeners.Remove(errors); trace.Switch.Level = previous; }
      });
   }

   private static void TestStationHardwareSummary()
   {
      FlowResources();
      BarChip.Language.LangService.Instance.SwitchLang("zh-CN");
      WithParameterFile(path => WithParameterFile(hardwarePath =>
      {
         using var hardware = new HardwareService(hardwarePath, new HardwareTestFactory());
         var source = ValidHardware("主测试源表");
         var spectrum = ValidHardware("光谱分析仪");
         spectrum.Kind = HardwareKind.Spectrometer;
         spectrum.Model = "Yokogawa AQ6360";
         var context = new AppContext(path);
         var motion = ValidHardware("运动控制服务器");
         motion.Kind = HardwareKind.MotionController;
         context.InitParam.GetAwaiter().GetResult();
         var bootstrapper = new NavigationBootstrapper(context, hardware);
         bootstrapper.Run();
         var manager = bootstrapper.Manager;
         var root = new ContentControl { Width = 1000, Height = 700 };
         root.SetResourceReference(Control.BackgroundProperty, "BackgroundBrush");
         RegionManager.SetRegionManager(root, manager);
         RegionManager.SetRegionName(root, RegionConstant.MainRegion);
         using var host = ThemeHost(root);
         var notifications = new StackPanel();
         HandyControl.Controls.Growl.SetToken(notifications, "HomePage");
         var trace = PresentationTraceSources.DataBindingSource;
         var previous = trace.Switch.Level;
         using var errors = new BindingErrors();
         trace.Switch.Level = SourceLevels.Warning;
         trace.Listeners.Add(errors);
         try
         {
            Complete(async () =>
            {
               Assert(await hardware.SaveAsync(source) && await hardware.SaveAsync(spectrum) && await hardware.SaveAsync(motion), "准备硬件失败。");
               await hardware.ConnectAsync(spectrum.Id);
            }, root);
            Request(manager, RegionConstant.MainRegion, nameof(TestSettingView));
            Layout(root);
            var view = (TestSettingView)ActiveView(manager, RegionConstant.MainRegion);
            var vm = (TestSettingViewModel)view.DataContext;
            Complete(() => vm.LoadedCommand.ExecuteAsync(null), root);
            var a = vm.AddStation(new StationInfoBase { Description = "工位1", Prefix = "A", SourceMeterId = source.Id, SpectrometerId = spectrum.Id, MotionControllerId = motion.Id });
            var b = vm.AddStation(new StationInfoBase { Description = "工位2", Prefix = "B", Index = 1, SourceMeterId = source.Id });
            vm.CurrentStation = a;
            Layout(root);
            var summary = (Border)view.FindName("StationSummary");
            var card = (ContentControl)view.FindName("StationSourceCard");
            var spectrumCard = (ContentControl)view.FindName("StationSpectrumCard");
            var condition = (ConditionBaseView)ActiveView(manager, RegionConstant.TestSettingContentRegion);
            var originalBounds = condition.TransformToAncestor(view).TransformBounds(new Rect(condition.RenderSize));
            summary.SetCurrentValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            Layout(root);
            Assert(condition.TransformToAncestor(view).TransformBounds(new Rect(condition.RenderSize)) == originalBounds,
               $"顶部摘要显隐改变了条件视图位置或尺寸：{originalBounds} → {condition.TransformToAncestor(view).TransformBounds(new Rect(condition.RenderSize))}。");
            summary.SetCurrentValue(UIElement.VisibilityProperty, Visibility.Visible);
            Layout(root);
            Assert(summary.ActualHeight <= 80 && summary.ActualWidth >= 400 && Descendants<TextBlock>(summary).Any(t => t.Text == "已连接"), "顶部工位摘要尺寸或连接状态错误。");
            var hardwareGroup = (StackPanel)view.FindName("StationHardwareGroup");
            var edit = (Button)view.FindName("StationSummaryEdit");
            Assert(edit.TranslatePoint(new Point(), summary).X - hardwareGroup.TranslatePoint(new Point(hardwareGroup.ActualWidth, 0), summary).X <= 14,
               "硬件组没有靠右贴近编辑按钮。");
            Assert(spectrumCard.TranslatePoint(new Point(), summary).X - card.TranslatePoint(new Point(card.ActualWidth, 0), summary).X <= 9,
               "硬件卡片之间仍平铺留出大量空白。");
            StationSnapshot(root, "station-wpf-sidebar-dark");
            StationSnapshot(summary, "station-wpf-sidebar-detail");
            AssertRenderedContrast(summary, ThemeMode.Dark);

            var conditionPage = (ConditionBaseViewModel)condition.DataContext;
            var previousPage = conditionPage.CurrentPage;
            conditionPage.CurrentPage = conditionPage.Items.Single(p => p.NavigateView == nameof(FlowConfigurationView)); Layout(root);
            var flow = (FlowConfigurationView)ActiveView(manager, RegionConstant.ConditionRegion);
            ((FlowConfigurationViewModel)flow.DataContext).IsRunPanelOpen = true;
            PumpFlowTask(Task.Delay(250), root);
            foreach (var (width, height) in new[] { (1920, 1080), (1366, 768), (1200, 680) })
            {
               MotionSnapshot(root, $"station-flow-compact-{width}", width, height);
               Assert(!Descendants<TextBlock>(flow).Any(t => t.IsVisible && (t.Text == "真实设备" || t.Text.Contains("拖入 Action 编排顺序") || t.Text.Contains("试运行使用工位绑定"))),
                  "流程页仍有常驻说明或真实设备徽标。");
               Assert(hardwareGroup.TranslatePoint(new Point(hardwareGroup.ActualWidth, 0), view).X <= edit.TranslatePoint(new Point(), view).X,
                  "三个硬件摘要与右侧编辑按钮重叠。");
            }
            conditionPage.CurrentPage = previousPage;
            MotionSnapshot(root, "station-summary-compact", 1000, 700); Layout(root);

            Complete(() => hardware.ConnectAsync(source.Id), root);
            Assert(Descendants<TextBlock>(card).Any(t => t.Text == "已连接"), "侧栏未实时反映硬件连接变化。");
            vm.CurrentStation = b;
            Layout(root);
            Assert(vm.SourceMeter.Selected.Id == source.Id && vm.Spectrometer.Selected.Id is null,
               "多工位选择同一设备失败或切换工位串用硬件引用。");
            Assert(card.Visibility == Visibility.Visible && spectrumCard.Visibility == Visibility.Collapsed,
               "未配置光谱仪时不应显示空卡片。");
            b.Info!.SourceMeterId = null;
            Layout(root);
            Assert(card.Visibility == Visibility.Collapsed && spectrumCard.Visibility == Visibility.Collapsed,
               "未配置任何硬件时，两张卡片及其占用空间都应隐藏。");
            StationSnapshot(root, "station-wpf-sidebar-empty-dark");
            b.Info.SpectrometerId = spectrum.Id;
            Layout(root);
            Assert(card.Visibility == Visibility.Collapsed && spectrumCard.Visibility == Visibility.Visible,
               "只配置光谱仪时，应只显示光谱仪卡片。");
            Assert(condition.TransformToAncestor(view).TransformBounds(new Rect(condition.RenderSize)) == originalBounds,
               "硬件卡片数量改变了右侧条件页的布局。");
            b.Info.SourceMeterId = source.Id;
            b.Info.SpectrometerId = null;
            var id = a.Id;
            var info = a.Info;
            var parameters = a.LivCondition;
            vm.UpdateStation(a, new StationInfoBase { Description = "工位一", Prefix = "X", Index = 9, SourceMeterId = source.Id, SpectrometerId = spectrum.Id });
            vm.CurrentStation = a;
            Assert(a.Id == id && ReferenceEquals(a.Info, info) && ReferenceEquals(a.LivCondition, parameters),
               "编辑硬件引用替换了工位身份或测试参数。");
            Assert(vm.HasStationChanges, "工位修改没有显示未保存状态。");
            Complete(vm.SaveParametersAsync, root);
            Assert(!vm.HasStationChanges, "保存成功后未清除工位修改提示。");
            var restored = new AppContext(path);
            restored.InitParam.GetAwaiter().GetResult();
            Assert(restored.Condition!.StationConditions[0].Info is { Description: "工位一", Index: 9 } saved
               && saved.SourceMeterId == source.Id && saved.SpectrometerId == spectrum.Id
               && restored.Condition.StationConditions[1].Info!.SourceMeterId == source.Id,
               "统一保存重启后丢失工位硬件引用。");

            a.Info!.Prefix = "尚未保存";
            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
               Complete(vm.SaveParametersAsync, root);
            Assert(vm.HasStationChanges && a.Info.Prefix == "尚未保存", "保存失败丢失修改或错误清除了提示。");
            Complete(() => hardware.DisconnectAsync(source.Id), root);
            source.Name = "改名后的源表";
            Complete(async () => Assert(await hardware.SaveAsync(source), "改名失败。"), root);
            Assert(Descendants<TextBlock>(card).Any(t => t.Text == source.Name), "硬件改名后侧栏仍显示旧名称。");
            Complete(async () => Assert(await hardware.DeleteAsync(source.Id), "删除硬件失败。"), root);
            Assert(a.Info.SourceMeterId == source.Id && vm.SourceMeter.Selected.IsMissing
               && Descendants<TextBlock>(card).Any(t => t.Text == "不可用"), "删除目录设备后未保留并提示失效引用。");

            var theme = new ThemeService(path + ".theme");
            try
            {
               Complete(() => theme.SetThemeAsync(ThemeMode.Light), root);
               AssertRenderedContrast(summary, ThemeMode.Light);
               StationSnapshot(root, "station-wpf-sidebar-light");
               b.Info!.SourceMeterId = null;
               vm.CurrentStation = b;
               Layout(root);
               Assert(card.Visibility == Visibility.Collapsed && spectrumCard.Visibility == Visibility.Collapsed,
                  "浅色主题也应隐藏未配置的硬件卡片。");
               StationSnapshot(root, "station-wpf-sidebar-empty-light");
            }
            finally { Complete(() => theme.SetThemeAsync(ThemeMode.Dark), root); File.Delete(path + ".theme"); }
            vm.CurrentStation = null;
            Layout(root);
            Assert(summary.Visibility == Visibility.Collapsed, "公共参数页没有隐藏工位信息。");

            // 老版本文件没有硬件引用，载入时保持未选择，不能默认绑定第一台设备。
            var legacy = JObject.Parse(File.ReadAllText(path));
            foreach (var station in (JArray)legacy["StationConditions"]!)
            {
               ((JObject)station["Info"]!).Remove("SourceMeterId");
               ((JObject)station["Info"]!).Remove("SpectrometerId");
            }
            File.WriteAllText(path, legacy.ToString());
            var older = new AppContext(path);
            older.InitParam.GetAwaiter().GetResult();
            Assert(older.Condition!.StationConditions.All(s => s.Info!.SourceMeterId is null && s.Info.SpectrometerId is null),
               "旧文件载入时新增了硬件绑定。");
            Assert(errors.Messages.Count == 0, "工位侧栏绑定错误：" + string.Join("\n", errors.Messages.Take(8)));
         }
         finally
         {
            trace.Listeners.Remove(errors); trace.Switch.Level = previous;
            HandyControl.Controls.Growl.SetToken(notifications, null);
            host.RootVisual = null;
            RegionManager.SetRegionManager(root, null);
            ContainerLocator.ResetContainer();
         }
      }));
   }

   private static void StationSnapshot(FrameworkElement element, string name)
   {
      var directory = Environment.GetEnvironmentVariable("BAR_STATION_PREVIEW_DIR");
      if (string.IsNullOrWhiteSpace(directory)) return;
      Directory.CreateDirectory(directory);
      element.UpdateLayout();
      Render(element, Path.Combine(directory, name + ".png"));
   }

   private static void CheckStationAppearance(StationInfoView view, ThemeMode mode)
   {
      var header = (Border)view.FindName("StationHeader");
      var title = (TextBlock)view.FindName("StationHeaderTitle");
      AssertColor(header.Background, mode == ThemeMode.Light ? "#6269B0" : "#11151B", "工位弹窗标题栏");
      AssertColor(title.Foreground, mode == ThemeMode.Light ? "#FFFFFF" : "#E9EDF5", "工位弹窗标题文字");
      AssertContrast(title.Foreground, header.Background, "标题栏文字");
      foreach (var name in new[] { "StationName", "StationPrefix", "StationIndex", "StationSourceMeter", "StationSpectrometer" })
      {
         var input = (Control)view.FindName(name);
         Assert(input.BorderThickness == new Thickness(0), "输入控件不应使用描边划分边界。");
         AssertContrast(input.Foreground, input.Background, $"{mode} {name}");
         Assert(((SolidColorBrush)input.Background).Color.A == 255, "输入控件应有不透明的默认背景。");
         if (input is ComboBox combo)
         {
            var fill = (Border)combo.Template.FindName("StationChoiceSurface", combo);
            Assert(fill.ActualWidth >= combo.ActualWidth - 1 && fill.ActualHeight >= combo.ActualHeight - 1,
               "设备下拉背景必须填满控件，不能依赖 ToggleButton 的默认尺寸。");
            AssertContrast(combo.Foreground, fill.Background, "设备下拉实际底色");
         }
      }
      var outlines = Descendants<Border>(view).Where(b => b.IsVisible && b.Opacity > 0 && b.BorderThickness != new Thickness(0)
         && b.BorderBrush is SolidColorBrush { Color: { A: > 0 } }).ToArray();
      Assert(outlines.Length == 0, "弹窗实际模板仍包含描边或分隔线：" + string.Join(", ",
         outlines.Select(b => $"{b.Name}/{b.TemplatedParent?.GetType().Name}/{b.BorderThickness}/{b.BorderBrush}")));
      var footer = (Border)view.FindName("StationFooter");
      Assert(footer.CornerRadius.BottomLeft == 8 && footer.CornerRadius.BottomRight == 8,
         "页脚背景覆盖了弹窗底部圆角。");
      foreach (var name in new[] { "StationConfirm", "StationCancel" })
      {
         var button = (Button)view.FindName(name);
         var normal = ((SolidColorBrush)button.Background).Color;
         Assert(normal.A == 255, "按钮应有默认底色。");
         AssertContrast(button.Foreground, button.Background, $"{mode} {name} 默认");
         SetControlState(button, typeof(UIElement), "IsKeyboardFocusedPropertyKey", true);
         SetControlState(button, typeof(UIElement), "IsMouseOverPropertyKey", true);
         Layout(view);
         Assert(((SolidColorBrush)button.Background).Color != normal, "按钮本地属性覆盖了悬停反馈。");
         AssertContrast(button.Foreground, button.Background, $"{mode} {name} 悬停");
         StationSnapshot(view, $"station-wpf-{name}-hover-{mode.ToString().ToLowerInvariant()}");
         var hover = ((SolidColorBrush)button.Background).Color;
         SetControlState(button, typeof(ButtonBase), "IsPressedPropertyKey", true);
         Layout(view);
         Assert(((SolidColorBrush)button.Background).Color != hover, "键盘焦点状态不应覆盖按钮按下反馈。");
         AssertContrast(button.Foreground, button.Background, $"{mode} {name} 按下");
         SetControlState(button, typeof(ButtonBase), "IsPressedPropertyKey", false);
         SetControlState(button, typeof(UIElement), "IsMouseOverPropertyKey", false);
         SetControlState(button, typeof(UIElement), "IsKeyboardFocusedPropertyKey", false);
      }
      Layout(view);
   }
}
