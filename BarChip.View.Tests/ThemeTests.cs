using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BarChip.Language;
using BarChip.PermissionControl;
using BarChip.PermissionControl.Persistence;
using BarChip.PermissionControl.Views;
using BarChip.View.Profiles;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;
using FileOperation;
using Prism.Modularity;
using Prism.Regions;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestThemeResources()
    {
        WithParameterFile(path =>
        {
            var theme = new ThemeService(path);
            var view = new StationInfoView();
            using var host = ThemeHost(view);
            Complete(theme.InitializeAsync, view);
            var input = Descendants<TextBox>(view).First();
            input.Text = "尚未保存的主题测试";
            var model = view.DataContext;
            var image = new Image { Width = 25, Height = 25 };
            BarChip.Share.Uc.ImageResource.SetKey(image, "LanguageSwitch");
            ((Grid)view.Content).Children.Add(image);
            Layout(view);
            var count = DictionaryCount(Application.Current.Resources);

            var dark = new ResourceDictionary { Source = new Uri("/BarChip.Share;component/Themes/Dark.xaml", UriKind.Relative) };
            var light = new ResourceDictionary { Source = new Uri("/BarChip.Share;component/Themes/Light.xaml", UriKind.Relative) };
            Assert(dark.Keys.Cast<string>().OrderBy(key => key).SequenceEqual(light.Keys.Cast<string>().OrderBy(key => key)),
                "两套调色板必须有相同的键。");
            for (var i = 0; i < 6; i++)
            {
                var mode = i % 2 == 0 ? ThemeMode.Light : ThemeMode.Dark;
                Complete(() => theme.SetThemeAsync(mode), view);
                AssertColor(view.Background, mode == ThemeMode.Light ? "#FFFFFF" : "#1F242D", "已打开视图背景");
                AssertColor(input.Foreground, mode == ThemeMode.Light ? "#202634" : "#E9EDF5", "已打开输入框文字");
                var drawing = (DrawingGroup)((DrawingImage)image.Source).Drawing;
                AssertColor(((GeometryDrawing)drawing.Children[1]).Brush,
                    mode == ThemeMode.Light ? "#FFFFFF" : "#E9EDF5", "语言矢量图标");
                Assert(ReferenceEquals(model, view.DataContext) && input.Text == "尚未保存的主题测试", "切换主题丢失了页面状态或输入。");
                Assert(DictionaryCount(Application.Current.Resources) == count, "重复切换累积资源字典。");
            }

            Complete(() => theme.SetThemeAsync(ThemeMode.Light), view);
            var login = new LoginView();
            host.RootVisual = login;
            Layout(login);
            AssertColor(((Grid)login.Content).Background, "#F4F6FA", "新打开登录页背景");
            foreach (var button in Descendants<Button>(login).Where(button => button.Content is string))
                AssertContrast(button.Foreground, button.Background, "浅色登录按钮");
            AssertColor((Brush)login.FindResource("HeaderBrush"), "#6269B0", "浅色标题栏必须为蓝紫色");
            AssertColor((Brush)login.FindResource("HeaderTextBrush"), "#FFFFFF", "浅色标题栏文字与图标");
            var dialog = new DialogHostView();
            AssertColor(dialog.Background, "#FFFFFF", "新打开弹窗背景");
            dialog.Close();

            // 真正实例化权限页面，包含局部 SystemColors 覆盖和 HandyControl 模板。
            var database = Path.Combine(Path.GetDirectoryName(path)!, "permission.db");
            try
            {
                using (var store = new LiteDbPermissionStore(new LiteDbPermissionOptions(database)))
                {
                    PermissionControlRuntime.ConfigureStore(store);
                    try
                    {
                        var permissions = new PermissionManagementView();
                        host.RootVisual = permissions;
                        Layout(permissions);
                        AssertColor(permissions.Background, "#F4F6FA", "权限页面背景");
                        AssertColor((Brush)permissions.Resources[SystemColors.WindowTextBrushKey], "#202634", "权限局部系统文字色");
                        Complete(() => theme.SetThemeAsync(ThemeMode.Dark), permissions);
                        AssertColor(permissions.Background, "#171B22", "已打开权限页面背景");
                        AssertColor((Brush)permissions.Resources[SystemColors.WindowTextBrushKey], "#E9EDF5", "权限局部系统文字色更新");
                    }
                    finally { PermissionControlRuntime.ClearConfiguredStore(); }
                }
            }
            finally { File.Delete(database); }
            host.RootVisual = null;
        });
    }

    private static void TestThemePersistence()
    {
        LangService.Instance.SwitchLang("zh-CN");
        WithParameterFile(path =>
        {
            var root = new StackPanel();
            using var host = ThemeHost(root);
            var theme = new ThemeService(path);
            Complete(theme.InitializeAsync, root);
            Assert(theme.CurrentTheme == ThemeMode.Dark && !File.Exists(path), "缺失偏好应默认深色，初始化不写文件。");
            Complete(() => theme.SetThemeAsync(ThemeMode.Light), root);
            Assert(LocalStorage.Instance.GetAsync<string>(path).GetAwaiter().GetResult() == "Light", "主题偏好未独立保存。");
            var restored = new ThemeService(path);
            Complete(restored.InitializeAsync, root);
            Assert(restored.CurrentTheme == ThemeMode.Light, "重启未恢复浅色主题。");
            foreach (var invalid in new[] { "", "broken json", "\"Unknown\"", "\"1\"", "null" })
            {
                File.WriteAllText(path, invalid);
                var fallback = new ThemeService(path);
                Complete(fallback.InitializeAsync, root);
                Assert(fallback.CurrentTheme == ThemeMode.Dark, "无效主题偏好未回退深色。");
            }
            File.WriteAllText(path, "\"Dark\"");
            var failure = new ThemeService(path);
            var home = ThemeHome(failure);
            HandyControl.Controls.Growl.SetToken(root, "HomePage");
            try
            {
                using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                Complete(failure.InitializeAsync, root);
                Assert(failure.CurrentTheme == ThemeMode.Dark, "不可读配置未回退。");
                Complete(() => home.ThemeSwitchCommand.ExecuteAsync(ThemeMode.Light), root);
                Assert(failure.CurrentTheme == ThemeMode.Light, "保存失败不应撤销本次换色。");
                Assert(Descendants<TextBlock>(root).Any(text => text.Text == LangService.Instance.GetValue("ThemeSaveFailed")),
                    "保存失败没有显示本地化提示。");
            }
            finally { HandyControl.Controls.Growl.SetToken(root, null); }
            Assert(File.ReadAllText(path) == "\"Dark\"", "保存失败不得破坏原设置。");
            Complete(() => failure.SetThemeAsync(ThemeMode.Dark), root);
        });
    }

    private static void TestThemeMenu()
    {
        WithParameterFile(path =>
        {
            LangService.Instance.SwitchLang("zh-CN");
            var theme = new ThemeService(path);
            var bootstrapper = new NavigationBootstrapper(CreateContext());
            bootstrapper.Run();
            var model = ThemeHome(theme);
            var home = new HomePageView { DataContext = model };
            // 使用真实首页内容，移入无激活的离屏宿主；不启动设备或正式应用。
            var root = (FrameworkElement)home.Content;
            home.Content = null;
            root.Resources = home.Resources;
            root.DataContext = model;
            root.Width = 1200;
            root.Height = 680;
            using var host = ThemeHost(root);
            Complete(theme.InitializeAsync, root);
            Complete(() => model.LoadedCommand.ExecuteAsync(null), root);
            var toggle = (ToggleButton)home.FindName("ThemeToggle");
            var popup = (Popup)home.FindName("ThemePopup");
            var dark = (Button)home.FindName("ThemeDarkItem");
            var light = (Button)home.FindName("ThemeLightItem");
            var content = Descendants<ContentControl>(root).FirstOrDefault(control => control.GetType() == typeof(ContentControl));
            if (content is not null)
            {
                content.Content = new StationInfoView();
                Layout(root);
            }
            try
            {
                model.PopupOpen = true;
                model.LanguageOpen = true;
                Assert(!model.PopupOpen && model.LanguageOpen, "语言和用户菜单没有互斥。");
                model.ThemeOpen = true;
                Layout(root);
                ((FrameworkElement)popup.Child).UpdateLayout();
                Assert(popup.IsOpen && !model.LanguageOpen && !model.PopupOpen, "主题菜单展开或互斥失败。");
                Assert(dark.Tag?.ToString() == "True" && light.Tag?.ToString() == "False", "深色当前项标记错误。");
                Assert(((FrameworkElement)popup.Child).ActualWidth <= 140 && ((FrameworkElement)popup.Child).ActualHeight <= 100,
                    "主题菜单应保持与语言菜单一致的紧凑尺寸。");
                SaveThemePreview(root, popup, "dark");
                SaveHeaderPreview(home, root, "dark");

                Assert(ReferenceEquals(light.Command, model.ThemeSwitchCommand), "浅色菜单命令未绑定。");
                Complete(() => model.ThemeSwitchCommand.ExecuteAsync(light.CommandParameter), root);
                Assert(!popup.IsOpen && theme.CurrentTheme == ThemeMode.Light, "菜单选择没有立即换色并关闭。");
                Assert(((DrawingGroup)((DrawingImage)((Image)toggle.Content).Source).Drawing).Children.Count == 3, "浅色入口未显示太阳。");
                model.ThemeOpen = true;
                Layout(root);
                ((FrameworkElement)popup.Child).UpdateLayout();
                Assert(light.Tag?.ToString() == "True" && dark.Tag?.ToString() == "False", "浅色当前项标记错误。");
                SaveThemePreview(root, popup, "light");
                SaveHeaderPreview(home, root, "light");
                LangService.Instance.SwitchLang("en-US");
                Layout(root);
                Assert((string)light.Content == "Light" && (string)toggle.ToolTip == "Switch theme", "主题菜单文案未实时切换语言。");

                var key = PressEscape(light);
                Layout(root);
                Assert(key.Handled && !popup.IsOpen && !model.ThemeOpen, "Popup 内的 Esc 未通过命令关闭主题菜单。");
                model.ThemeOpen = true;
                Layout(root);
                popup.SetCurrentValue(Popup.IsOpenProperty, false);
                Layout(root);
                Assert(!model.ThemeOpen && toggle.IsChecked == false, "Popup 关闭后入口状态未同步。");

                var languagePopup = (Popup)home.FindName("LanguagePopup");
                model.LanguageOpen = true;
                Layout(root);
                Assert(languagePopup.IsOpen, "语言菜单未展开。");
                Assert(PressEscape(Descendants<Button>(languagePopup.Child).First()).Handled
                       && !model.LanguageOpen, "语言菜单的 Esc 未绑定关闭命令。");

                var userPopup = (Popup)home.FindName("UserPopup");
                model.PopupOpen = true;
                Layout(root);
                Assert(userPopup.IsOpen, "用户菜单未展开。");
                Assert(PressEscape(Descendants<Button>(userPopup.Child).First()).Handled
                       && !model.PopupOpen, "用户菜单的 Esc 未绑定关闭命令。");
            }
            finally
            {
                model.CloseHeaderMenusCommand.Execute(null);
                Complete(() => theme.SetThemeAsync(ThemeMode.Dark), root);
                LangService.Instance.SwitchLang("zh-CN");
                host.RootVisual = null;
                home.Close();
                Prism.Ioc.ContainerLocator.ResetContainer();
            }
        });
    }

    private static HomePageViewModel ThemeHome(ThemeService theme) => new(
        System.Reflection.DispatchProxy.Create<IRegionManager, NavigationRecorder>(),
        new OnDemandModuleLoader(null!, new ModuleCatalog()), CreateContext(), theme);

    private static KeyEventArgs PressEscape(UIElement target)
    {
        var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), 0, Key.Escape)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        };
        target.RaiseEvent(key);
        return key;
    }

    private static ThemeWindowHost ThemeHost(FrameworkElement root) => new(root);

    // Application 只向其 Window 集合广播应用资源变化；裸 HwndSource 不代表真实应用窗口。
    private sealed class ThemeWindowHost : IDisposable
    {
        private readonly Window _window;

        public ThemeWindowHost(FrameworkElement root)
        {
            _window = new Window
            {
                Width = 1200, Height = 680, Left = -32000, Top = -32000,
                WindowStartupLocation = WindowStartupLocation.Manual,
                ShowInTaskbar = false, ShowActivated = false, Content = root
            };
            _window.Show();
            Layout(root);
        }

        public FrameworkElement? RootVisual
        {
            set => _window.Content = value;
        }

        public void Dispose() => _window.Close();
    }

    private static int DictionaryCount(ResourceDictionary dictionary) =>
        1 + dictionary.MergedDictionaries.Sum(DictionaryCount);

    private static void AssertColor(Brush brush, string expected, string description) =>
        Assert(brush is SolidColorBrush solid && solid.Color == (Color)ColorConverter.ConvertFromString(expected),
            $"{description}：预期 {expected}，实际 {brush}。");

    private static void SaveThemePreview(FrameworkElement root, Popup popup, string name)
    {
        var directory = Environment.GetEnvironmentVariable("BAR_THEME_PREVIEW_DIR");
        if (string.IsNullOrEmpty(directory))
            return;
        Directory.CreateDirectory(directory);
        Render(root, Path.Combine(directory, $"{name}.png"));
        Render((FrameworkElement)popup.Child, Path.Combine(directory, $"{name}-menu.png"));
    }

    private static void SaveHeaderPreview(HomePageView home, FrameworkElement root, string name)
    {
        var directory = Environment.GetEnvironmentVariable("BAR_HEADER_PREVIEW_DIR");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        var header = (FrameworkElement)home.FindName("HeaderBar");
        var model = (ToggleButton)home.FindName("HeaderTestModel");
        var mode = (ComboBox)home.FindName("HeaderTestMode");
        var viewModel = (HomePageViewModel)home.DataContext;
        var themeWasOpen = viewModel.ThemeOpen;
        model.Content = "BAR-01";
        mode.ItemsSource = new[] { "自动测试", "手动测试" };
        mode.SelectedIndex = 0;
        Layout(root);
        Render(header, Path.Combine(directory, $"header-{name}.png"));
        foreach (var input in new Control[] { model, mode })
            SetControlState(input, typeof(UIElement), "IsMouseOverPropertyKey", true);
        Layout(root);
        Render(header, Path.Combine(directory, $"header-{name}-hover.png"));
        foreach (var input in new Control[] { model, mode })
            SetControlState(input, typeof(UIElement), "IsMouseOverPropertyKey", false);
        mode.IsDropDownOpen = true;
        Layout(root);
        var popup = (Popup)mode.Template.FindName("PART_Popup", mode);
        ((FrameworkElement)popup.Child).UpdateLayout();
        Render((FrameworkElement)popup.Child, Path.Combine(directory, $"header-{name}-options.png"));
        mode.IsDropDownOpen = false;
        mode.ItemsSource = null;
        model.Content = null;
        viewModel.ThemeOpen = themeWasOpen;
        Layout(root);
    }

    private static void Render(FrameworkElement element, string path)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth),
            (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        // RenderTargetBitmap.Render 会包含宿主中的偏移；VisualBrush 将控件完整映射到截图区域。
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
            drawing.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.Fill }, null,
                new Rect(0, 0, element.ActualWidth, element.ActualHeight));
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path);
        encoder.Save(output);
    }
}
