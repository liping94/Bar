using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using HandyControl.Controls;
using Window = System.Windows.Window;

namespace BarChip.Share.Uc
{
    
    /*
      接受返回值的调用
       await WinTypeDialog.ShowDialog<CompressView, CompressViewModel>(owner:Application.Current.MainWindow,info:new DialogInfo{MaskOpacity = 0.1},initialize:s=>s.FileNames = data.Arguments).GetResultAsync<bool>();
      不初始化ViewModel 可接受返回值
      await WinTypeDialog.ShowDialog<CompressView>().GetResultAsync<bool>();
      直接显示窗口
      WinTypeDialog.ShowDialog<CompressView>();
     */
    
    public class WinDialog : Window
    {
        /// <summary>
        /// 带 ViewModel 初始化的弹窗方法
        /// </summary>
        /// <param name="hostCall">视图实例回调</param>
        /// <param name="owner">父窗口</param>
        /// <param name="info">窗口初始化参数</param>
        /// <param name="initialize">初始化ViewModel回调</param>
        /// <returns>已配置内容及关闭行为的对话框实例。</returns>
        /// <typeparam name="T">View类型</typeparam>
        /// <typeparam name="TVm">ViewModel类型</typeparam>
        public static WinDialog ShowDialog<T, TVm>(Action<Window>? hostCall = null, Window? owner = null, DialogInfo? info = null, Action<TVm>? initialize = null)
            where T : UserControl
            where TVm : class, new()
        {
            info ??= new DialogInfo();

            // 线程安全检查
            if (!Application.Current.Dispatcher.CheckAccess())
                return Application.Current.Dispatcher.Invoke(() => ShowDialog<T, TVm>(hostCall, owner, info, initialize));

            // 1. 调用核心构建逻辑
            var dialog = CreateDialogInternal<T>(hostCall, owner, info);

            // 2. 执行特有的 ViewModel 初始化逻辑
            dialog.Initialize<TVm>(s => initialize?.Invoke(s));
            // 3. 显示并聚焦
            dialog.Show();
            dialog.FocusToTop();
            return dialog;
        }

        /// <summary>
        /// 普通弹窗方法
        /// </summary>
        /// <param name="hostCall">需要在宿主窗口执行的回调。</param>
        /// <param name="owner">所属对象。</param>
        /// <param name="info">描述信息。</param>
        /// <returns>已配置内容及关闭行为的对话框实例。</returns>
        public static WinDialog ShowDialog<T>(Action<Window>? hostCall = null, Window? owner = null, DialogInfo? info = null)
            where T : UserControl
        {
            info ??= new DialogInfo();

            // 线程安全检查
            if (!Application.Current.Dispatcher.CheckAccess())
                return Application.Current.Dispatcher.Invoke(() => ShowDialog<T>(hostCall, owner, info));

            // 1. 调用核心构建逻辑
            var dialog = CreateDialogInternal<T>(hostCall, owner, info);

            // 2. 显示并聚焦
            dialog.Show();
            dialog.FocusToTop();
            return dialog;
        }

        /// <summary>
        /// 核心私有方法：负责构建 UI 和处理窗口逻辑，但不负责 Show
        /// </summary>
        /// <param name="hostCall">需要在宿主窗口执行的回调。</param>
        /// <param name="owner">所属对象。</param>
        /// <param name="info">描述信息。</param>
        /// <returns>已配置内容及关闭行为的对话框实例。</returns>
        private static WinDialog CreateDialogInternal<T>(Action<Window>? hostCall, Window? owner, DialogInfo info)
            where T : UserControl
        {
            // --- 窗口基础设置 ---
            var dialog = new WinDialog
            {
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                AllowsTransparency = true,
                ResizeMode = ResizeMode.NoResize,
                Title = info.Title ?? ""
            };
            dialog.SetResourceReference(FontFamilyProperty, "UiFontFamily");
            hostCall?.Invoke(dialog);

            // --- 背景与边框 ---
            var brush = new SolidColorBrush();
            brush.Color = info.Background switch
            {
                null => Colors.Black,
                SolidColorBrush solidColor => solidColor.Color,
                _ => brush.Color
            };
            brush.Opacity = info.MaskOpacity ?? 0.1;
            var border = new Border { Background = brush, CornerRadius = info.CornerRadius ?? new CornerRadius(0) };
            dialog.Content = border;
            dialog.Background = brush;

            // --- 内容实例化与布局 ---
            var content = Activator.CreateInstance<T>();
            content.VerticalAlignment = VerticalAlignment.Center;
            content.HorizontalAlignment = HorizontalAlignment.Center;
            content.Height = info.Height ?? content.Height;
            content.Width = info.Width ?? content.Width;
            border.Child = content;

            var thickness = info.Margin ?? new Thickness(5);

            // --- 拖动逻辑 ---
            if (info.IsDragElement)
            {
                WindowAttach.SetIsDragElement(dialog, true);

                // 使用 Lambda 捕获局部变量 dialog 和 thickness，替代原有的 Local Function
                EventHandler locationHandler = (_, _) =>
                {
                    if (!info.IsLayer || Application.Current.MainWindow == null || Application.Current.MainWindow.Visibility != Visibility.Visible || Application.Current.MainWindow.Opacity == 0) return;
                    var targetLeft = dialog.Left - thickness.Left;
                    var targetTop = dialog.Top - thickness.Top;
                    //计算偏移量
                    var deltaX = targetLeft - Application.Current.MainWindow.Left;
                    var deltaY = targetTop - Application.Current.MainWindow.Top;

                    // 如果移动距离微乎其微（忽略浮点误差），则不处理，避免抖动
                    if (Math.Abs(deltaX) < 0.1 && Math.Abs(deltaY) < 0.1)
                        return;
                    Application.Current.MainWindow.Left = dialog.Left - thickness.Left;
                    Application.Current.MainWindow.Top = dialog.Top - thickness.Top;
                    foreach (Window window in Application.Current.MainWindow.OwnedWindows)
                    {
                        if (window == dialog || window.Visibility != Visibility.Visible || window.Opacity == 0) continue;

                        window.Left += deltaX;
                        window.Top += deltaY;
                    }
                };

                dialog.LocationChanged -= locationHandler;
                dialog.LocationChanged += locationHandler;
            }

            // --- Owner 与 尺寸位置逻辑 ---
            if (null != owner)
            {
                if (info.AdaptiveToOwner)
                {
                    dialog.Height = CalculateWindowDimension(owner, thickness, true);
                    dialog.Width = CalculateWindowDimension(owner, thickness, false);
                    dialog.Left = owner.WindowState == WindowState.Maximized ? 0 : owner.Left + thickness.Left;
                    dialog.Top = owner.WindowState == WindowState.Maximized ? 0 : owner.Top + thickness.Top;
                }
                else
                {
                    SetSizeToContent(dialog, content);
                }
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                SetSizeToContent(dialog, content);
            }

            return dialog;
        }

        // 辅助方法：设置自适应内容尺寸
        /// <summary>
        /// 设置按内容自适应尺寸。
        /// </summary>
        /// <param name="dialog">对话框。</param>
        /// <param name="content">页面内容。</param>
        private static void SetSizeToContent(WinDialog dialog, FrameworkElement content)
        {
            dialog.SizeToContent = SizeToContent.WidthAndHeight;
            dialog.Padding = new Thickness(10);
            dialog.Width = content.Width + 20;
            dialog.Height = content.Height + 20;
        }

        /// <summary>
        /// 计算窗口尺寸的辅助方法
        /// </summary>
        /// <param name="parent">父级对象。</param>
        /// <param name="margin">外边距。</param>
        /// <param name="isHeight">是否处理高度方向。</param>
        /// <returns>经最小值和最大值约束后的窗口尺寸。</returns>
        private static double CalculateWindowDimension(Window parent, Thickness margin, bool isHeight)
        {
            var dimension = isHeight ? parent.ActualHeight : parent.ActualWidth;
            // 处理窗口最大化的情况
            if (parent.WindowState == WindowState.Maximized)
                return dimension;
            // 减去边距
            if (isHeight)
                return dimension - margin.Top - margin.Bottom;
            return dimension - margin.Left - margin.Right;
        }

    }

    public static class WinTypeDialogExtension
    {
        /// <summary>
        /// 初始化当前对象的编辑或运行状态。
        /// </summary>
        /// <param name="win">对话框宿主窗口。</param>
        /// <param name="action">流程动作。</param>
        /// <returns>已配置内容及关闭行为的对话框实例。</returns>
        public static WinDialog Initialize<T>(this WinDialog win, Action<T>? action = null) where T : class
        {
            if (!Application.Current.Dispatcher.CheckAccess())
                return Application.Current.Dispatcher.Invoke(() => Initialize(win, action));
            if (win.Content is not Border border || (border.Child as FrameworkElement)?.DataContext is not T vm)
                throw new InvalidOperationException($"未在用户控件中设置DataContext为{typeof(T).Name}");
            action?.Invoke(vm);
            return win;
        }

        /// <summary>
        /// 获取操作结果。
        /// </summary>
        /// <param name="win">对话框宿主窗口。</param>
        /// <returns>异步返回匹配的目标对象；不存在时为 null。</returns>
        public static async ValueTask<T?> GetResultAsync<T>(this WinDialog win)
        {
            if (win.Content is not Border border || (border.Child as FrameworkElement)?.DataContext is not IDialogResultable<T> vm)
                return default;
            var tcs = new TaskCompletionSource<T>();
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                vm.CloseAction = () =>
                {
                    win.Dispatcher.Invoke(win
                        .Close);
                };

            });
            win.Closing += WinOnClosing;
            win.Closed += WinOnClosed;
            return await tcs.Task.ConfigureAwait(false); ;
            void WinOnClosing(object sender, CancelEventArgs e)
            {
                tcs.TrySetResult(vm.Result);
            }
            void WinOnClosed(object sender, EventArgs e)
            {
                win.Closing -= WinOnClosing;
                win.Closed -= WinOnClosed;
                vm.CloseAction = null;
            }
        }

        /// <summary>
        /// 窗口顶层显示
        /// </summary>
        /// <param name="window">窗口。</param>
        public static void FocusToTop(this Window window)
        {
           
            var intPtr = new WindowInteropHelper(window).Handle;
            var hWnd = new HWND(intPtr);
            Win32Api.ShowWindowAsync(hWnd, SHOW_WINDOW_CMD.SW_SHOWNORMAL);
            Win32Api.SetForegroundWindow(hWnd);
        }


    }
    
    public class DialogInfo
    {
        /// <summary>
        /// 遮罩透明度
        /// </summary>
        public double? MaskOpacity { get; set; } = 0.1;

        /// <summary>
        /// 显示宽度
        /// </summary>
        public double? Width { get; set; }

        /// <summary>
        /// 显示高度
        /// </summary>
        public double? Height { get; set; }

        /// <summary>
        /// 窗口标题
        /// </summary>
        public string? Title { get; set; }

        /// <summary>
        /// 外边距。
        /// </summary>
        public Thickness? Margin { get; set; }

        /// <summary>
        /// 显示圆角（遮罩）
        /// </summary>
        public CornerRadius? CornerRadius { get; set; }

        /// <summary>
        /// 是否可拖动
        /// </summary>
        public bool IsDragElement { get; set; } = true;

        /// <summary>
        /// 大小自适应主窗口
        /// </summary>
        public bool AdaptiveToOwner { get; set; } = true;

        /// <summary>
        /// 窗口背景色（遮罩）
        /// </summary>
        public Brush? Background { get; set; }

        /// <summary>
        /// 是否是遮罩显示，如果是遮罩显示那么当前窗口移动时，主窗口也跟随移动
        /// </summary>
        public bool IsLayer { get; set; } = true;
    }
    
    public interface IDialogResultable<T>
    {
        /// <summary>
        /// 操作结果。
        /// </summary>
        T Result { get; set; }

        /// <summary>
        /// 关闭窗口的回调。
        /// </summary>
        Action CloseAction { get; set; }
    }
}
