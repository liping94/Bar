using BarChip.Flow.Operation;
using BarChip.View.Services.Diagnostics;
using BarChip.View.Services.Plots;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using ScottPlot.WPF;
using BarChip.View.Models;

namespace BarChip.View.Uc;

/// <summary>
/// ScottPlot 的视图适配器；ViewModel 仅提供曲线数据，不持有图表控件。
/// </summary>
public sealed class OperationPlot : ContentControl
{
   private WpfPlot? _plot;
   private readonly List<ScrollViewer> _scrollers = new();
   private readonly List<ScrollContentPresenter> _viewports = new();
   private DispatcherOperation? _pending;
   private bool _autoscale;
   private bool _userViewport;
   private PlotViewportState? _renderedViewportState;
   private bool _restoreViewport;
   private PlotTypeConfigurationService? _subscribedStore;
   private PlotTypeConfigurationService? _initializedStore;
   private Window? _ownerWindow;
   private UserControl? _retentionHost;
   private bool _windowClosed;
   private PlotTypeDefinition? _resolvedConfiguration;
   private bool _configurationLoaded;
   private string _resolvedId = "";
   private int _bindingVersion;
   private ConfiguredPlotRenderer? _renderer;
   private PlotFrame? _renderedFrame;

   // 数据绑定可能已经切换到下一颗 Chip，导出仍应使用最近一次成功绘制的数据和样式。
   private readonly record struct PlotFrame(
      PlotTypeDefinition? Configuration,
      IReadOnlyList<OperationCurveSeries> Series,
      IReadOnlyList<OperationOverlapTrace>? Overlap,
      string XLabel,
      string YLabel,
      ScottPlot.Color Surface,
      ScottPlot.Color Foreground,
      ScottPlot.Color Line,
      bool ShowHeading);

   public static readonly DependencyProperty ConfigurationProperty=DependencyProperty.Register(nameof(Configuration),typeof(PlotTypeDefinition),typeof(OperationPlot),new PropertyMetadata(null,DataChanged));
   public static readonly DependencyProperty ConfigurationIdProperty=DependencyProperty.Register(nameof(ConfigurationId),typeof(string),typeof(OperationPlot),new PropertyMetadata("",ConfigurationBindingChanged));
   public static readonly DependencyProperty ConfigurationServiceProperty=DependencyProperty.Register(nameof(ConfigurationService),typeof(PlotTypeConfigurationService),typeof(OperationPlot),new PropertyMetadata(null,ConfigurationBindingChanged));
   public static readonly DependencyProperty ViewportRequestProperty=DependencyProperty.Register(nameof(ViewportRequest),typeof(PlotViewportRequest),typeof(OperationPlot),new PropertyMetadata(null,ViewportChanged));
   public static readonly DependencyProperty ViewportStateProperty = DependencyProperty.Register(
      nameof(ViewportState), typeof(PlotViewportState), typeof(OperationPlot),
      new PropertyMetadata(null, (d, _) =>
      {
         var control = (OperationPlot)d;
         // 先保存旧点位，再切换范围；复用绘图表面，避免每颗 Chip、每个点位都先出现空白。
         control.ChangeViewport();
         control.Schedule(true);
      }));
   public PlotViewportState? ViewportState
   {
      get => (PlotViewportState?)GetValue(ViewportStateProperty);
      set => SetValue(ViewportStateProperty, value);
   }
   public static readonly DependencyProperty RenderEmptyProperty=DependencyProperty.Register(nameof(RenderEmpty),typeof(bool),typeof(OperationPlot),new PropertyMetadata(false,DataChanged));
   public static readonly DependencyProperty PrioritizeInitialRenderProperty = DependencyProperty.Register(
      nameof(PrioritizeInitialRender), typeof(bool), typeof(OperationPlot), new PropertyMetadata(false));
   /// <summary>
   /// 弹窗首帧和生产页恢复在 Loaded 阶段准备；后续数据更新仍合并到后台队列。
   /// </summary>
   public bool PrioritizeInitialRender { get => (bool)GetValue(PrioritizeInitialRenderProperty); set => SetValue(PrioritizeInitialRenderProperty, value); }
   public static readonly DependencyProperty RetainPlotOnUnloadProperty = DependencyProperty.Register(
      nameof(RetainPlotOnUnload), typeof(bool), typeof(OperationPlot), new PropertyMetadata(false));
   /// <summary>
   /// 缓存页面临时卸载时保留已绘制表面，返回菜单时直接复用；弹窗仍按默认方式释放。
   /// </summary>
   public bool RetainPlotOnUnload { get => (bool)GetValue(RetainPlotOnUnloadProperty); set => SetValue(RetainPlotOnUnloadProperty, value); }
   public static readonly DependencyProperty RequireControlForZoomProperty = DependencyProperty.Register(nameof(RequireControlForZoom), typeof(bool), typeof(OperationPlot), new PropertyMetadata(false));
   /// <summary>
   /// 是否需要按住 Ctrl 才允许滚轮缩放。
   /// </summary>
   public bool RequireControlForZoom { get => (bool)GetValue(RequireControlForZoomProperty); set => SetValue(RequireControlForZoomProperty, value); }
   public static readonly DependencyProperty ShowConfigurationHeadingProperty=DependencyProperty.Register(nameof(ShowConfigurationHeading),typeof(bool),typeof(OperationPlot),new PropertyMetadata(true,DataChanged));
   public static readonly DependencyProperty ErrorTextProperty=DependencyProperty.Register(nameof(ErrorText),typeof(string),typeof(OperationPlot),new PropertyMetadata(""));
   public static readonly DependencyProperty UseBasicStyleWhenMissingConfigurationProperty=DependencyProperty.Register(nameof(UseBasicStyleWhenMissingConfiguration),typeof(bool),typeof(OperationPlot),new PropertyMetadata(false,ConfigurationBindingChanged));
   /// <summary>
   /// 配置信息。
   /// </summary>
   public PlotTypeDefinition? Configuration {get=>(PlotTypeDefinition?)GetValue(ConfigurationProperty);set=>SetValue(ConfigurationProperty,value);}
   /// <summary>
   /// 配置信息标识。
   /// </summary>
   public string ConfigurationId {get=>(string)GetValue(ConfigurationIdProperty);set=>SetValue(ConfigurationIdProperty,value);}
   /// <summary>
   /// 当前实际使用的曲线配置标识。
   /// </summary>
   internal string EffectiveConfigurationId => _resolvedId;
   /// <summary>
   /// 配置访问服务。
   /// </summary>
   public PlotTypeConfigurationService? ConfigurationService {get=>(PlotTypeConfigurationService?)GetValue(ConfigurationServiceProperty);set=>SetValue(ConfigurationServiceProperty,value);}
   /// <summary>
   /// 图表视口调整请求。
   /// </summary>
   public PlotViewportRequest? ViewportRequest {get=>(PlotViewportRequest?)GetValue(ViewportRequestProperty);set=>SetValue(ViewportRequestProperty,value);}
   /// <summary>
   /// 是否绘制空图表。
   /// </summary>
   public bool RenderEmpty {get=>(bool)GetValue(RenderEmptyProperty);set=>SetValue(RenderEmptyProperty,value);}
   /// <summary>
   /// 是否显示配置标题。
   /// </summary>
   public bool ShowConfigurationHeading {get=>(bool)GetValue(ShowConfigurationHeadingProperty);set=>SetValue(ShowConfigurationHeadingProperty,value);}
   /// <summary>
   /// 错误信息文本。
   /// </summary>
   public string ErrorText
   {
      get => (string)GetValue(ErrorTextProperty);
      private set => SetValue(ErrorTextProperty, value);
   }
   /// <summary>
   /// 配置缺失时是否使用基础图表样式。
   /// </summary>
   public bool UseBasicStyleWhenMissingConfiguration {get=>(bool)GetValue(UseBasicStyleWhenMissingConfigurationProperty);set=>SetValue(UseBasicStyleWhenMissingConfigurationProperty,value);}
   /// <summary>
   /// 已配置的坐标轴。
   /// </summary>
   internal IReadOnlyDictionary<string,ScottPlot.IAxis>? ConfiguredAxes=>_renderer?.Axes;
   /// <summary>
   /// 横向显示的纵轴标题。
   /// </summary>
   internal IReadOnlyList<HorizontalAxisTitles.Entry> HorizontalTitles => _renderer?.HorizontalTitles ?? [];
   /// <summary>
   /// 已创建的对象数量。
   /// </summary>
   internal static int CreatedCount { get; private set; }
   /// <summary>
   /// 当前活动对象数量。
   /// </summary>
   internal static int LiveCount { get; private set; }
   /// <summary>
   /// 已完成的绘制次数。
   /// </summary>
   internal int DrawCount { get; private set; }
   /// <summary>
   /// 初始化 OperationPlot 实例。
   /// </summary>
   public OperationPlot()
   {
      SetResourceReference(SurfaceProperty, "SurfaceBrush");
      SetResourceReference(AxisBrushProperty, "TextSecondaryBrush");
      SetResourceReference(LineBrushProperty, "AccentTextBrush");
      Loaded += OnLoaded;
      Unloaded += OnUnloaded;
      SizeChanged += (_, _) => Schedule(false);
      IsVisibleChanged += (_, _) => Schedule(false);
      DataContextChanged += (_, _) => Schedule(true);
   }

   /// <summary>
   /// 处理图表上的预览滚轮事件。
   /// </summary>
   /// <param name="e">事件参数。</param>
   protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
   {
      base.OnPreviewMouseWheel(e);
      HandleMouseWheel(e, Keyboard.Modifiers);
   }

   /// <summary>
   /// 处理图表滚轮缩放并保留页面滚动行为。
   /// </summary>
   /// <param name="e">事件参数。</param>
   /// <param name="modifiers">当前按下的修饰键。</param>
   internal void HandleMouseWheel(MouseWheelEventArgs e, ModifierKeys modifiers)
   {
      // 截断隧道路由，避免 ScottPlot 和外层 ScrollViewer 同时消费一次滚轮。
      e.Handled = true;
      if (RequireControlForZoom && !modifiers.HasFlag(ModifierKeys.Control))
      {
         ForwardScroll(e);
         return;
      }
      if (_plot is not null) ZoomAt(e.Delta, _plot.GetPlotPixelPosition(e));
   }

   /// <summary>先滚动工位内的节点；到达边界后继续滚动外层工位列表，避免鼠标陷在嵌套滚动区。</summary>
   private void ForwardScroll(MouseWheelEventArgs e)
   {
      foreach (var scroller in _scrollers)
      {
         var canScroll = e.Delta > 0 ? scroller.VerticalOffset > .1
            : scroller.VerticalOffset < scroller.ScrollableHeight - .1;
         if (!canScroll) continue;
         scroller.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
         { RoutedEvent = Mouse.MouseWheelEvent, Source = scroller });
         return;
      }
   }

   /// <summary>
   /// 处理图表鼠标按下时的交互状态。
   /// </summary>
   /// <param name="e">事件参数。</param>
   protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
   {
      base.OnPreviewMouseDown(e);
      if (_plot is not null && e.ChangedButton is MouseButton.Left or MouseButton.Right) _userViewport = true;
   }
   protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
   {
      base.OnPreviewMouseUp(e);
      // ScottPlot 在冒泡阶段完成平移，等本次输入处理完再记住范围。
      Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(SaveViewport));
   }

   /// <summary>
   /// 围绕指定位置缩放图表坐标范围。
   /// </summary>
   /// <param name="delta">滚轮或移动的增量。</param>
   /// <param name="pixel">像素位置。</param>
   internal void ZoomAt(int delta, ScottPlot.Pixel pixel)
   {
      if (_plot is null || delta == 0) return;
      var plot = _plot.Plot;
      var rect = plot.RenderManager.LastRender.DataRect;
      if (rect.Width <= 0 || rect.Height <= 0) return;
      var x = Math.Clamp((pixel.X / plot.ScaleFactor - rect.Left) / rect.Width, 0, 1);
      var y = Math.Clamp((rect.Bottom - pixel.Y / plot.ScaleFactor) / rect.Height, 0, 1);
      var factor = Math.Pow(.85, Math.Clamp(delta / 120d, -10, 10));
      foreach (var axis in _renderer?.Axes.Values ?? plot.Axes.GetAxes())
      {
         var span = axis.Max - axis.Min;
         var anchor = axis.Min + span * (axis is ScottPlot.IXAxis ? x : y);
         var min = anchor - (anchor - axis.Min) * factor;
         var max = anchor + (axis.Max - anchor) * factor;
         if (double.IsFinite(min) && double.IsFinite(max) && max > min) axis.Range.Set(min, max);
      }
      _userViewport = true;
      _renderer?.ConstrainRanges();
      SaveViewport();
      _plot.Refresh();
   }

   /// <summary>
   /// 在控件加载后连接数据和界面事件。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void OnLoaded(object sender, RoutedEventArgs e)
   {
      _windowClosed = false;
      BindConfiguration();
      ObserveOwnerWindow();
      DetachViewport();
      _retentionHost = null;
      for (DependencyObject? ancestor = VisualTreeHelper.GetParent(this); ancestor is not null; ancestor = VisualTreeHelper.GetParent(ancestor))
      {
         // 最外层页面仍在显示时卸载的是虚拟化条目，整页导航卸载才保留表面。
         if (ancestor is UserControl page) _retentionHost = page;
         if (ancestor is ScrollContentPresenter presenter) _viewports.Add(presenter);
         if (ancestor is ScrollViewer scroller) _scrollers.Add(scroller);
      }
      foreach (var scroller in _scrollers) scroller.ScrollChanged += OnScroll;
      Schedule(true);
      // 弹窗首帧和缓存页面恢复都在显示前准备好，避免等待后台队列期间出现空白或旧数据。
      if (PrioritizeInitialRender) RenderPending();
   }
   /// <summary>
   /// 在控件卸载时断开数据和界面事件。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void OnUnloaded(object sender, RoutedEventArgs e)
   {
      if(_subscribedStore is not null)_subscribedStore.Changed-=StoreChanged;
      _subscribedStore=null;
      _bindingVersion++;
      _pending?.Abort(); _pending = null;
      DetachViewport();
      if (RetainPlotOnUnload && _retentionHost?.IsLoaded != true) SaveViewport();
      else Release();
      _retentionHost = null;
   }
   /// <summary>窗口关闭时释放缓存表面；弱事件不会使已移除的图表一直被主窗口持有。</summary>
   private void ObserveOwnerWindow()
   {
      var window = RetainPlotOnUnload ? Window.GetWindow(this) : null;
      if (ReferenceEquals(window, _ownerWindow)) return;
      if (_ownerWindow is not null) WeakEventManager<Window, EventArgs>.RemoveHandler(_ownerWindow, nameof(Window.Closed), OnOwnerWindowClosed);
      _ownerWindow = window;
      if (window is not null) WeakEventManager<Window, EventArgs>.AddHandler(window, nameof(Window.Closed), OnOwnerWindowClosed);
   }
   private void OnOwnerWindowClosed(object? sender, EventArgs e)
   {
      if (!ReferenceEquals(sender, _ownerWindow)) return;
      _windowClosed = true;
      _bindingVersion++;
      _pending?.Abort(); _pending = null;
      if (_subscribedStore is not null) _subscribedStore.Changed -= StoreChanged;
      _subscribedStore = null;
      DetachViewport();
      Release();
      if (_ownerWindow is not null) WeakEventManager<Window, EventArgs>.RemoveHandler(_ownerWindow, nameof(Window.Closed), OnOwnerWindowClosed);
      _ownerWindow = null;
   }
   /// <summary>
   /// 取消订阅图表视口。
   /// </summary>
   private void DetachViewport()
   {
      foreach (var scroller in _scrollers) scroller.ScrollChanged -= OnScroll;
      _scrollers.Clear(); _viewports.Clear();
   }
   /// <summary>
   /// 在滚动位置变化后更新图表绘制状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void OnScroll(object sender, ScrollChangedEventArgs e) => Schedule(false);
   /// <summary>
   /// 判断图表是否位于当前可见区域。
   /// </summary>
   /// <returns>图表是否位于当前可见区域。</returns>
   private bool InViewport()
   {
      if (!IsLoaded || !IsVisible || ActualWidth <= 0 || ActualHeight <= 0) return false;
      try { return _viewports.All(viewport => TransformToAncestor(viewport).TransformBounds(new Rect(RenderSize)).IntersectsWith(new Rect(viewport.RenderSize))); }
      catch (InvalidOperationException) { return false; }
   }
   /// <summary>
   /// 释放当前持有的资源或设备使用权。
   /// </summary>
   private void Release()
   {
      if (_plot is null) return;
      SaveViewport();
      _plot.Plot.Clear(); Content = null;
      _plot.Plot.Dispose();
      _plot = null; LiveCount--;
      _renderer=null;
      _renderedFrame = null;
      _userViewport = false;
      _renderedViewportState = null;
   }

   private IEnumerable<KeyValuePair<string, ScottPlot.IAxis>> ViewportAxes()
   {
      if (_renderer is not null) return _renderer.Axes;
      return _plot is null ? [] : BasicViewportAxes(_plot.Plot);
   }

   private static IReadOnlyDictionary<string, ScottPlot.IAxis> BasicViewportAxes(ScottPlot.Plot plot) =>
      new Dictionary<string, ScottPlot.IAxis>
      {
         ["x"] = plot.Axes.Bottom, ["y"] = plot.Axes.Left, ["right"] = plot.Axes.Right
      };

   private void SaveViewport()
   {
      if (!_userViewport || _renderedViewportState is null) return;
      foreach (var (id, axis) in ViewportAxes())
         if (double.IsFinite(axis.Min) && double.IsFinite(axis.Max) && axis.Max > axis.Min)
            _renderedViewportState.Ranges[id] = (axis.Min, axis.Max);
   }
   private void ChangeViewport()
   {
      SaveViewport();
      _renderedViewportState = ViewportState;
      _userViewport = false;
      _restoreViewport = true;
   }
   private void RestoreViewport()
   {
      if (!_restoreViewport) return;
      _restoreViewport = false;
      if (_renderedViewportState?.Ranges.Count is not > 0) return;
      foreach (var (id, axis) in ViewportAxes())
         if (_renderedViewportState.Ranges.TryGetValue(id, out var range)) axis.Range.Set(range.Min, range.Max);
      _userViewport = true;
      _renderer?.ConstrainRanges();
   }

   /// <summary>
   /// 在曲线配置绑定变化后重新连接配置服务。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="e">事件参数。</param>
   private static void ConfigurationBindingChanged(DependencyObject d,DependencyPropertyChangedEventArgs e)=>((OperationPlot)d).BindConfiguration();
   /// <summary>
   /// 绑定配置信息。
   /// </summary>
   private async void BindConfiguration()
   {
      if(_subscribedStore is not null)_subscribedStore.Changed-=StoreChanged;
      _subscribedStore=null;
      if (!ReferenceEquals(ConfigurationService, _initializedStore)) _resolvedConfiguration = null;
      _configurationLoaded=false;ErrorText="";
      var version = ++_bindingVersion;
      if(!IsLoaded)return;
      var store=ConfigurationService;
      _resolvedId = ConfigurationId;
      if(store is null||ConfigurationId.Length == 0){_resolvedConfiguration=null;if(Configuration is null&&ConfigurationId.Length>0)ErrorText=BarChip.Language.LangService.Instance.GetValue("UiNoChartLibraryProvided");Schedule(true);return;}
      _subscribedStore=store;store.Changed+=StoreChanged;
      try
      {
         // 同一个服务已初始化后，菜单返回只需读取当前内存快照；不能再等待正在保存配置的锁。
         if (!ReferenceEquals(store, _initializedStore))
         {
            // 切换到其它型号或服务时清理旧图；同一服务的菜单恢复不经过此等待。
            Schedule(true);
            await store.InitializeAsync();
         }
         if(!IsLoaded||version!=_bindingVersion)return;
         _initializedStore = store;
         _configurationLoaded=true;ResolveConfiguration();
         UpdateConfigurationStatus();Schedule(true);
      }
      catch (Exception ex)
      {
         if (IsLoaded && version == _bindingVersion)
         {
            Serilog.Log.Warning(ex, "加载曲线设置失败");
            ErrorText = BarChip.Language.LangService.Instance.GetValue("UiChartSettingsLoadFailed");
            Release();
         }
      }
   }
   /// <summary>
   /// 在持久化数据变化后刷新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void StoreChanged(object? sender,PlotTypeChangedEventArgs e)
   {
      Dispatcher.BeginInvoke(new Action(()=>
      {
         if(!IsLoaded||sender!=_subscribedStore||(!e.AllTypesChanged&&e.ConfigId!=_resolvedId))return;
         ResolveConfiguration();UpdateConfigurationStatus();Schedule(true);
      }));
   }
   /// <summary>
   /// 解析配置信息。
   /// </summary>
   private void ResolveConfiguration()
   {
      _resolvedId = ConfigurationId;
      var next = _subscribedStore?.Find(_resolvedId);
      if (_resolvedConfiguration is { } previous && next is not null
         && previous == (next with
         {
            Axes = previous.Axes, Series = previous.Series, ActionIds = previous.ActionIds,
            OverlapPointStyles = previous.OverlapPointStyles
         })
         && previous.Axes.SequenceEqual(next.Axes) && previous.Series.SequenceEqual(next.Series)
         && previous.ActionIds.SequenceEqual(next.ActionIds)
         && previous.OverlapPointStyles.Count == next.OverlapPointStyles.Count
         && previous.OverlapPointStyles.All(entry => next.OverlapPointStyles.GetValueOrDefault(entry.Key) == entry.Value)) return;
      // 配置值完全相同则复用旧快照，返回菜单时不重复创建多轴布局。
      _resolvedConfiguration = next;
   }
   /// <summary>
   /// 更新配置有效状态。
   /// </summary>
   private void UpdateConfigurationStatus() => ErrorText = _resolvedConfiguration is not null || _resolvedId.Length == 0 ? "" :
      UseBasicStyleWhenMissingConfiguration ? BarChip.Language.LangService.Instance.Format("Ui0IsNotConfiguredUsingBasicStyling", _resolvedId) : BarChip.Language.LangService.Instance.Format("UiChartTypeNotFound0", _resolvedId);
   /// <summary>
   /// 根据视口请求更新图表显示范围。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="e">事件参数。</param>
   private static void ViewportChanged(DependencyObject d,DependencyPropertyChangedEventArgs e)
   {
      var control=(OperationPlot)d;if(control._plot is null||e.NewValue is not PlotViewportRequest request)return;
      if(request.Scale==0){control._renderedViewportState?.Ranges.Clear();control.ViewportState?.Ranges.Clear();control._userViewport=false;control.Schedule(true);return;}
      foreach(var a in control._renderer?.Axes.Values??Enumerable.Empty<ScottPlot.IAxis>()){var center=(a.Min+a.Max)/2;var half=(a.Max-a.Min)*request.Scale/2;a.Range.Set(center-half,center+half);}
      control._userViewport=true;
      control._renderer?.ConstrainRanges();
      control.SaveViewport();
      control._plot.Refresh();
   }

   public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(nameof(Series),
      typeof(IReadOnlyList<OperationCurveSeries>), typeof(OperationPlot), new PropertyMetadata(null, DataChanged));
   public static readonly DependencyProperty OverlapTracesProperty = DependencyProperty.Register(nameof(OverlapTraces),
      typeof(IReadOnlyList<OperationOverlapTrace>), typeof(OperationPlot), new PropertyMetadata(null, DataChanged));
   public static readonly DependencyProperty XLabelProperty = DependencyProperty.Register(nameof(XLabel), typeof(string), typeof(OperationPlot), new PropertyMetadata("", DataChanged));
   public static readonly DependencyProperty YLabelProperty = DependencyProperty.Register(nameof(YLabel), typeof(string), typeof(OperationPlot), new PropertyMetadata("", DataChanged));
   public static readonly DependencyProperty SurfaceProperty = DependencyProperty.Register(nameof(Surface), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.Transparent, ThemeChanged));
   public static readonly DependencyProperty AxisBrushProperty = DependencyProperty.Register(nameof(AxisBrush), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.Gray, ThemeChanged));
   public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(nameof(LineBrush), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.Transparent, ThemeChanged));
   /// <summary>
   /// 曲线系列配置集合。
   /// </summary>
   public IReadOnlyList<OperationCurveSeries>? Series { get => (IReadOnlyList<OperationCurveSeries>?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
   public IReadOnlyList<OperationOverlapTrace>? OverlapTraces
   {
      get => (IReadOnlyList<OperationOverlapTrace>?)GetValue(OverlapTracesProperty);
      set => SetValue(OverlapTracesProperty, value);
   }
   /// <summary>
   /// 横坐标标签。
   /// </summary>
   public string XLabel { get => (string)GetValue(XLabelProperty); set => SetValue(XLabelProperty, value); }
   /// <summary>
   /// 纵坐标标签。
   /// </summary>
   public string YLabel { get => (string)GetValue(YLabelProperty); set => SetValue(YLabelProperty, value); }
   /// <summary>
   /// 绘制区域。
   /// </summary>
   public Brush Surface { get => (Brush)GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }
   /// <summary>
   /// 坐标轴画刷。
   /// </summary>
   public Brush AxisBrush { get => (Brush)GetValue(AxisBrushProperty); set => SetValue(AxisBrushProperty, value); }
   /// <summary>
   /// 线条画刷。
   /// </summary>
   public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
   /// <summary>
   /// 图表控件。
   /// </summary>
   internal WpfPlot? PlotControl => _plot;
   /// <summary>
   /// 在运行数据变化后更新关联状态。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="e">事件参数。</param>
   private static void DataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
   {
      var control = (OperationPlot)d;
      if (e.Property != SeriesProperty && e.Property != OverlapTracesProperty) control._userViewport = false;
      control.Schedule(!control._userViewport);
   }
   /// <summary>
   /// 在主题变化后更新关联状态。
   /// </summary>
   /// <param name="d">目标依赖对象。</param>
   /// <param name="e">事件参数。</param>
   private static void ThemeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((OperationPlot)d).Schedule(false);
   /// <summary>
   /// 合并刷新请求并安排下一次图表绘制。
   /// </summary>
   /// <param name="autoscale">是否自动调整坐标范围。</param>
   private void Schedule(bool autoscale)
   {
      _autoscale |= autoscale;
      if (_windowClosed || !IsLoaded || _pending is { Status: DispatcherOperationStatus.Pending }) return;
      // 配置异步完成或首次尺寸稍后就绪时，也优先完成放大图的首次绘制。
      var priority = PrioritizeInitialRender && _plot is null ? DispatcherPriority.Loaded : DispatcherPriority.Background;
      _pending = Dispatcher.BeginInvoke(priority, new Action(RenderPending));
   }
   /// <summary>
   /// 绘制待处理内容。
   /// </summary>
   private void RenderPending()
   {
      if (_pending is { Status: DispatcherOperationStatus.Pending }) _pending.Abort();
      _pending = null;
      if (_windowClosed) return;
      // 菜单切换或重新布局不是滚出视口；保留上一帧，尺寸恢复后再更新。
      if (RetainPlotOnUnload && (!IsLoaded || !IsVisible || ActualWidth <= 0 || ActualHeight <= 0)) return;
      if (!InViewport() || (!RenderEmpty && (OverlapTraces?.Count ?? Series?.Count ?? 0) == 0)) { Release(); return; }
      if(Configuration is null&&ConfigurationId.Length>0&&_resolvedConfiguration is null
         && !(_configurationLoaded&&(_resolvedId.Length==0||UseBasicStyleWhenMissingConfiguration))){Release();return;}
      if(Configuration is null&&_resolvedConfiguration is null&&_renderer is not null)
      {
         // 配置模式切回基础图时重置图形内容，不替换 WPF 表面。
         _renderer.Reset(_plot!.Plot);
         _renderer = null;
         _plot.Plot.Axes.Bottom.IsVisible = _plot.Plot.Axes.Left.IsVisible = true;
         _plot.Plot.Axes.Right.IsVisible = Series?.Any(s => s.RightAxis) == true;
         _plot.Plot.Axes.DefaultGrid.IsVisible = true;
      }
      var scale = _autoscale || _plot is null; _autoscale = false;
      if (_plot is null)
      {
         _plot = new WpfPlot();
         OperationPlotImageExport.Attach(_plot, CreateImageExportPlot);
         Content = _plot; CreatedCount++; LiveCount++;
         _renderedViewportState = ViewportState;
         _restoreViewport = true;
      }
      Draw(scale && !_userViewport);
   }
   /// <summary>
   /// 将配置颜色转换为绘图库使用的颜色值。
   /// </summary>
   /// <param name="brush">绘制使用的画刷。</param>
   /// <returns>绘图库使用的颜色值。</returns>
   private static ScottPlot.Color Color(Brush brush) => brush is SolidColorBrush b
      ? new ScottPlot.Color(b.Color.R, b.Color.G, b.Color.B, b.Color.A) : ScottPlot.Colors.Transparent;
   /// <summary>
   /// 绘制当前图表数据并应用有效配置。
   /// </summary>
   /// <param name="autoscale">是否自动调整坐标范围。</param>
   private void Draw(bool autoscale)
   {
      if (_plot is null) return;
      var configuration = Configuration ?? _resolvedConfiguration;
      if (configuration is not null)
      {
         if (PlotConfigurationRules.Validate(configuration) is { } error)
         {
            ErrorText = error;
            return;
         }
         _renderer ??= new ConfiguredPlotRenderer();
      }
      var frame = new PlotFrame(configuration, Series ?? Array.Empty<OperationCurveSeries>(), OverlapTraces,
         XLabel, YLabel, Color(Surface), Color(AxisBrush), Color(LineBrush), ShowConfigurationHeading);
      DrawFrame(_plot.Plot, frame, _renderer, autoscale);
      RestoreViewport();
      if (_renderer is not null) ErrorText = _renderer.MissingSources;
      _renderedFrame = frame;
      _plot.Refresh();
      DrawCount++;
      OperationStartupMetrics.Mark("first-plot-drawn");
   }

   /// <summary>按最近绘制的数据和当前坐标范围创建独立导出图，调用方负责释放。</summary>
   internal ScottPlot.Plot CreateImageExportPlot()
   {
      if (_plot is null || _renderedFrame is not { } frame)
         throw new InvalidOperationException("No rendered chart is available to export.");

      var export = new ScottPlot.Plot();
      try
      {
         var renderer = frame.Configuration is null ? null : new ConfiguredPlotRenderer();
         DrawFrame(export, frame, renderer, autoscale: false);
         var exportAxes = renderer?.Axes ?? BasicViewportAxes(export);
         foreach (var (id, liveAxis) in ViewportAxes())
         {
            if (!exportAxes.TryGetValue(id, out var exportAxis)) continue;
            exportAxis.IsVisible = liveAxis.IsVisible;
            if (double.IsFinite(liveAxis.Min) && double.IsFinite(liveAxis.Max) && liveAxis.Max > liveAxis.Min)
               exportAxis.Range.Set(liveAxis.Min, liveAxis.Max);
         }
         renderer?.ConstrainRanges();
         return export;
      }
      catch
      {
         export.Dispose();
         throw;
      }
   }

   /// <summary>页面和离屏导出共用同一套坐标轴、曲线与样式绘制。</summary>
   private static void DrawFrame(ScottPlot.Plot plot, PlotFrame frame, ConfiguredPlotRenderer? renderer, bool autoscale)
   {
      if (frame.Configuration is { } configuration && renderer is not null)
      {
         renderer.Draw(plot, configuration, frame.Series, frame.Surface, frame.Foreground,
            autoscale, frame.ShowHeading, frame.Overlap);
         return;
      }

      plot.Clear();
      plot.FigureBackground.Color = frame.Surface;
      plot.DataBackground.Color = frame.Surface;
      plot.Axes.Color(frame.Foreground);
      plot.Grid.MajorLineColor = frame.Foreground.WithAlpha(.12);
      plot.XLabel(frame.XLabel); plot.YLabel(frame.YLabel);
      plot.Axes.Bottom.Label.FontSize = plot.Axes.Left.Label.FontSize = plot.Axes.Right.Label.FontSize = 12;
      plot.Axes.Right.Label.Text = frame.Series.Any(s => s.RightAxis) ? "V" : "";
      plot.Legend.FontName = "Microsoft YaHei";
      plot.Legend.BackgroundColor = frame.Surface;
      plot.Legend.FontColor = frame.Foreground;
      plot.Legend.OutlineColor = ScottPlot.Colors.Transparent;
      plot.Legend.ShadowColor = ScottPlot.Colors.Transparent;
      var traces = frame.Overlap ?? frame.Series
         .Select(series => new OperationOverlapTrace(-1, series.Name, series)).ToArray();
      if (frame.Overlap is not null) plot.ShowLegend(ScottPlot.Alignment.LowerRight);
      else if (traces.Count > 1) plot.ShowLegend(); else plot.HideLegend();
      foreach (var trace in traces)
      {
         var series = trace.Curve;
         if (series.X.Length == 0 || series.X.Length != series.Y.Length) continue;
         var line = plot.Add.Scatter(series.X, series.Y);
         line.MarkerSize = 0; line.LineWidth = 1.6f;
         line.Color = frame.Overlap is not null ? PlotOverlapColors.Resolve(trace.PointPosition)
            : series.RightAxis ? ScottPlot.Color.FromHex("69C7AD") : frame.Line;
         line.LegendText = trace.PointName;
         if (series.RightAxis) line.Axes.YAxis = plot.Axes.Right;
      }
      if (autoscale && traces.Count > 0) plot.Axes.AutoScale();
   }
}
