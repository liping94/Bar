using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using BarChip.Hardware.Abstractions;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestStationDialogInteraction()
    {
        WithParameterFile(path =>
        {
            using var hardware = new HardwareService(path, new HardwareTestFactory());
            var view = new StationInfoView();
            using var vm = (StationInfoViewModel)view.DataContext;
            var host = new Window
            {
                Content = new HandyControl.Controls.DialogContainer { Child = new Grid() },
                Width = 1000, Height = 850, Left = -32000, Top = -32000,
                ShowActivated = false, ShowInTaskbar = false
            };
            var token = "station-dialog-" + Guid.NewGuid().ToString("N");
            var theme = new ThemeService(path + ".theme");
            HandyControl.Controls.Dialog.SetToken(host, token);
            HandyControl.Controls.Dialog? dialog = null;
            try
            {
                host.Show();
                var devices = Enumerable.Range(1, 12).Select(i => ValidHardware($"源表 {i:00}")).ToArray();
                var osa = ValidHardware("光谱仪 01"); osa.Kind = HardwareKind.Spectrometer;
                Complete(async () =>
                {
                    foreach (var device in devices.Append(osa)) Assert(await hardware.SaveAsync(device), "目录准备失败");
                }, host);
                var bindings = devices.Take(3).Select((d, i) =>
                    new StationDeviceBinding(Guid.NewGuid(), $"smu{i + 1}", $"源表别名 {i + 1}", StationDeviceKinds.SourceMeter, d.Id)).ToList();
                bindings.Add(new(Guid.NewGuid(), "osa1", "光谱仪", StationDeviceKinds.Spectrometer, osa.Id));
                vm.Initialize(new StationInfo { Description = "多设备工位", DeviceBindings = bindings }, hardware);
                dialog = HandyControl.Controls.Dialog.Show(view, token);
                Layout(host);
                Assert(view.IsLoaded && Window.GetWindow(view) == host, "未在真实 HandyControl Dialog 中验证");
                var scroll = (ScrollViewer)view.FindName("StationScroll");
                var group = vm.Groups.Single(g => g.Kind == HardwareKind.SourceMeter);
                var batch = Descendants<Expander>(view).Single(e => ReferenceEquals(e.DataContext, group));
                var row = group.Bindings.First();

                foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
                {
                    Complete(() => theme.SetThemeAsync(mode), host); Layout(host);
                    scroll.ScrollToVerticalOffset(220); Layout(host);
                    AssertRenderedContrast((FrameworkElement)view.FindName("StationHardwareGroup"), mode);
                    StationSnapshot(view, $"station-dialog-colors-{mode.ToString().ToLowerInvariant()}");

                    batch.IsExpanded = true; Layout(host);
                    Assert(!Descendants<ScrollViewer>(batch).Any(), "批量列表仍有嵌套滚动区域");
                    scroll.ScrollToVerticalOffset(200); Layout(host);
                    var before = scroll.VerticalOffset;
                    StationWheel(Descendants<CheckBox>(batch).First(), -120); Layout(host);
                    Assert(scroll.VerticalOffset > before, "批量列表滚轮没有交给主滚动区");
                    AssertRenderedContrast(batch, mode);
                    batch.IsExpanded = false; row.IsReplacing = true; Layout(host);

                    var picker = Descendants<ComboBox>(view).Single(c => ReferenceEquals(c.DataContext, row));
                    picker.BringIntoView(); Layout(host);
                    var original = row.DeviceId;
                    before = scroll.VerticalOffset;
                    SetControlState(picker, typeof(UIElement), "IsKeyboardFocusWithinPropertyKey", true);
                    StationWheel(picker, -120); Layout(host);
                    Assert(row.DeviceId == original && scroll.VerticalOffset > before,
                        "关闭的替换框抢占滚轮、误换设备或没有滚动页面");
                    SetControlState(picker, typeof(UIElement), "IsKeyboardFocusWithinPropertyKey", false);

                    picker.BringIntoView(); Layout(host);
                    picker.IsDropDownOpen = true; Layout(host);
                    var popup = (Popup)picker.Template.FindName("PART_Popup", picker);
                    var menu = Descendants<ScrollViewer>(popup.Child).Single();
                    Assert(menu.ScrollableHeight > 0, "未生成可滚动的设备菜单");
                    before = scroll.VerticalOffset;
                    StationWheel(menu, -120); Layout(host);
                    Assert(menu.VerticalOffset > 0 && scroll.VerticalOffset == before && picker.IsDropDownOpen,
                        "菜单滚动改变外层页面或意外关闭下拉框");
                    menu.ScrollToBottom(); Layout(host); StationWheel(menu, -120); Layout(host);
                    Assert(scroll.VerticalOffset == before && picker.IsDropDownOpen && row.DeviceId == original,
                        "菜单底部的滚轮泄漏到外层或改变设备");
                    AssertRenderedContrast((FrameworkElement)popup.Child, mode);
                    Assert(PressEscape(picker).Handled && !picker.IsDropDownOpen && vm.Result is not null,
                        "Esc 关闭菜单时取消了整个工位编辑");

                    picker.IsDropDownOpen = true; Layout(host);
                    scroll.ScrollToVerticalOffset(before + 40); Layout(host);
                    Assert(!picker.IsDropDownOpen, "主滚动区移动后设备菜单悬留在旧位置");
                    row.IsReplacing = false; Layout(host);
                }
            }
            finally
            {
                dialog?.Close();
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), host);
                HandyControl.Controls.Dialog.SetToken(host, null); host.Close();
                File.Delete(path + ".theme");
            }
        });
    }

    private static void StationWheel(UIElement target, int delta)
    {
        var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta)
        {
            RoutedEvent = Mouse.PreviewMouseWheelEvent
        };
        target.RaiseEvent(args);
        if (args.Handled) return;
        args.RoutedEvent = Mouse.MouseWheelEvent;
        target.RaiseEvent(args);
    }
}
