using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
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
   private static void TestStationHardwareEditor() => TestStationKeyEditor();

   private static void TestStationHardwareSummary() => TestStationKeySummary();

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
      AssertColor(header.Background, mode == ThemeMode.Light ? "#FAFAFB" : "#141414", "工位弹窗标题栏");
      AssertColor(title.Foreground, mode == ThemeMode.Light ? "#25282D" : "#E8E8EA", "工位弹窗标题文字");
      AssertContrast(title.Foreground, header.Background, "标题栏文字");
      foreach (var name in new[] { "StationName", "StationPrefix", "StationIndex" })
      {
         var input = (Control)view.FindName(name);
         Assert(input.BorderThickness == new Thickness(0), "工位输入框应以底色区分，不绘制边框。");
         AssertContrast(input.Foreground, input.Background, $"{mode} {name}");
         Assert(((SolidColorBrush)input.Background).Color.A == 255, "输入控件应有不透明的默认背景。");
         var normal = ((SolidColorBrush)input.Background).Color;
         SetControlState(input, typeof(UIElement), "IsKeyboardFocusWithinPropertyKey", true);
         Assert(((SolidColorBrush)input.Background).Color != normal, "工位输入框缺少键盘焦点底色反馈。");
         AssertContrast(input.Foreground, input.Background, $"{mode} {name} 焦点");
         SetControlState(input, typeof(UIElement), "IsKeyboardFocusWithinPropertyKey", false);
      }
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
      var batch = Descendants<Expander>(view).First();
      var batchHeader = (ToggleButton)batch.Template.FindName("BatchHeader", batch);
      var toggle = (IToggleProvider)new ToggleButtonAutomationPeer(batchHeader);
      Assert(!batch.IsExpanded && batchHeader.BorderThickness == new Thickness(0), "批量添加应默认收起且无描边。");
      toggle.Toggle(); Layout(view);
      Assert(batch.IsExpanded, "批量添加的原生切换操作失效。");
      AssertContrast(batchHeader.Foreground, batchHeader.Background, $"{mode} 批量添加");
      batchHeader.BringIntoView(); Layout(view);
      StationSnapshot(view, $"station-keys-batch-{mode.ToString().ToLowerInvariant()}");
      toggle.Toggle(); Layout(view);
      var row = ((StationInfoViewModel)view.DataContext).AllBindings.First();
      row.ReplaceCommand.Execute(null); Layout(view);
      var picker = Descendants<ComboBox>(view).Single(c => ReferenceEquals(c.DataContext, row));
      Assert(picker.BorderThickness == new Thickness(0), "替换设备应使用无描边输入框。");
      picker.BringIntoView(); Layout(view); picker.IsDropDownOpen = true; Layout(view);
      AssertContrast(picker.Foreground, picker.Background, $"{mode} 替换设备");
      StationSnapshot(view, $"station-keys-replace-{mode.ToString().ToLowerInvariant()}");
      var popup = Descendants<Popup>(picker).Single();
      var popupSurface = (Border)picker.Template.FindName("DevicePopupSurface", picker);
      Assert(popupSurface.BorderThickness == new Thickness(0), "替换设备弹出层仍有描边。");
      Assert(picker.ActualHeight >= 50, "替换设备选中项的名称和型号被固定高度截断。");
      StationSnapshot((FrameworkElement)popup.Child, $"station-keys-replace-list-{mode.ToString().ToLowerInvariant()}");
      Assert(PressEscape(picker).Handled && !picker.IsDropDownOpen, "替换设备菜单应保留 Esc 关闭行为。");
      row.ReplaceCommand.Execute(null);
      Descendants<ScrollViewer>(view).First().ScrollToHome();
      Layout(view);
   }
}
