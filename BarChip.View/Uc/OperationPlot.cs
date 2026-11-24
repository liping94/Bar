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
   private PlotTypeDefinition? _resolvedConfiguration;
   private bool _configurationLoaded;
   private string _resolvedId = "";
   private int _bindingVersion;
   private ConfiguredPlotRenderer? _renderer;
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
   /// 弹窗首帧在 Loaded 阶段准备；后续数据更新仍合并到后台队列。
   /// </summary>
   public bool PrioritizeInitialRender { get => (bool)GetValue(PrioritizeInitialRenderProperty); set => SetValue(PrioritizeInitialRenderProperty, value); }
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
      BindConfiguration();
      DetachViewport();
      for (DependencyObject? ancestor = VisualTreeHelper.GetParent(this); ancestor is not null; ancestor = VisualTreeHelper.GetParent(ancestor))
      {
         if (ancestor is ScrollContentPresenter presenter) _viewports.Add(presenter);
         if (ancestor is ScrollViewer scroller) _scrollers.Add(scroller);
      }
      foreach (var scroller in _scrollers) scroller.ScrollChanged += OnScroll;
      Schedule(true);
      // 新弹窗的内容尚未创建，不能让其首帧等待低优先级刷新队列。
      if (PrioritizeInitialRender && _plot is null) RenderPending();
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
      DetachViewport(); Release();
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
      _userViewport = false;
      _renderedViewportState = null;
   }

   private IEnumerable<KeyValuePair<string, ScottPlot.IAxis>> ViewportAxes()
   {
      if (_renderer is not null) return _renderer.Axes;
      if (_plot is null) return [];
      return new Dictionary<string, ScottPlot.IAxis>
      {
         ["x"] = _plot.Plot.Axes.Bottom, ["y"] = _plot.Plot.Axes.Left, ["right"] = _plot.Plot.Axes.Right
      };
   }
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
      _subscribedStore=null;_resolvedConfiguration=null;_configurationLoaded=false;ErrorText="";
      var version = ++_bindingVersion;
      if(!IsLoaded)return;
      var store=ConfigurationService;
      _resolvedId = ConfigurationId;
      if(store is null||ConfigurationId.Length == 0){if(Configuration is null&&ConfigurationId.Length>0)ErrorText=BarChip.Language.LangService.Instance.GetValue("UiNoChartLibraryProvided");Schedule(true);return;}
      _subscribedStore=store;store.Changed+=StoreChanged;
      try
      {
         await store.InitializeAsync();
         if(!IsLoaded||version!=_bindingVersion)return;
         _configurationLoaded=true;ResolveConfiguration();
         UpdateConfigurationStatus();Schedule(true);
      }
      catch(Exception ex){if(IsLoaded&&version==_bindingVersion){ErrorText=ex.GetBaseException().Message;Release();}}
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
      _resolvedConfiguration = _subscribedStore?.Find(_resolvedId);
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
   public static readonly DependencyProperty XLabelProperty = DependencyProperty.Register(nameof(XLabel), typeof(string), typeof(OperationPlot), new PropertyMetadata("", DataChanged));
   public static readonly DependencyProperty YLabelProperty = DependencyProperty.Register(nameof(YLabel), typeof(string), typeof(OperationPlot), new PropertyMetadata("", DataChanged));
   public static readonly DependencyProperty SurfaceProperty = DependencyProperty.Register(nameof(Surface), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.Transparent, ThemeChanged));
   public static readonly DependencyProperty AxisBrushProperty = DependencyProperty.Register(nameof(AxisBrush), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.Gray, ThemeChanged));
   public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(nameof(LineBrush), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.Transparent, ThemeChanged));
   /// <summary>
   /// 曲线系列配置集合。
   /// </summary>
   public IReadOnlyList<OperationCurveSeries>? Series { get => (IReadOnlyList<OperationCurveSeries>?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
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
      if (e.Property != SeriesProperty) control._userViewport = false;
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
      if (!IsLoaded || _pending is { Status: DispatcherOperationStatus.Pending }) return;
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
      if (!InViewport() || (!RenderEmpty && Series?.Count is not > 0)) { Release(); return; }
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
         _plot = new WpfPlot(); Content = _plot; CreatedCount++; LiveCount++;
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
      var plot = _plot.Plot;
      if((Configuration??_resolvedConfiguration) is { } configuration)
      {
         if(PlotConfigurationRules.Validate(configuration) is { } error){ErrorText=error;return;}
         _renderer??=new ConfiguredPlotRenderer();
         _renderer.Draw(plot,configuration,Series??Array.Empty<OperationCurveSeries>(),Color(Surface),Color(AxisBrush),autoscale,ShowConfigurationHeading);
         RestoreViewport();
         ErrorText=_renderer.MissingSources;_plot.Refresh();DrawCount++;OperationStartupMetrics.Mark("first-plot-drawn");return;
      }
      plot.Clear();
      plot.FigureBackground.Color = Color(Surface);
      plot.DataBackground.Color = Color(Surface);
      plot.Axes.Color(Color(AxisBrush));
      plot.Grid.MajorLineColor = Color(AxisBrush).WithAlpha(.12);
      plot.XLabel(XLabel); plot.YLabel(YLabel);
      plot.Axes.Bottom.Label.FontSize = plot.Axes.Left.Label.FontSize = plot.Axes.Right.Label.FontSize = 12;
      plot.Axes.Right.Label.Text = Series?.Any(s => s.RightAxis) == true ? "V" : "";
      plot.Legend.FontName = "Microsoft YaHei";
      plot.Legend.BackgroundColor = Color(Surface);
      plot.Legend.FontColor = Color(AxisBrush);
      plot.Legend.OutlineColor = ScottPlot.Colors.Transparent;
      plot.Legend.ShadowColor = ScottPlot.Colors.Transparent;
      if (Series?.Count > 1) plot.ShowLegend(); else plot.HideLegend();
      foreach (var series in Series ?? Array.Empty<OperationCurveSeries>())
      {
         if (series.X.Length == 0 || series.X.Length != series.Y.Length) continue;
         var line = plot.Add.Scatter(series.X, series.Y);
         line.MarkerSize = 0; line.LineWidth = 1.6f;
         line.Color = series.RightAxis ? ScottPlot.Color.FromHex("69C7AD") : Color(LineBrush);
         line.LegendText = series.Name;
         if (series.RightAxis) line.Axes.YAxis = plot.Axes.Right;
      }
      if (autoscale && Series?.Count > 0) plot.Axes.AutoScale();
      RestoreViewport();
      _plot.Refresh();
      DrawCount++;
      OperationStartupMetrics.Mark("first-plot-drawn");
   }
}
