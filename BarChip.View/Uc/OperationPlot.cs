using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using BarChip.Flow;
using BarChip.View.Services;
using ScottPlot.WPF;
using BarChip.View.Models;

namespace BarChip.View.Uc;

/// <summary>ScottPlot 的视图适配器；ViewModel 仅提供曲线数据，不持有图表控件。</summary>
public sealed class OperationPlot : ContentControl
{
   private WpfPlot? _plot;
   private ScrollViewer? _scroller;
   private ScrollContentPresenter? _viewport;
   private DispatcherOperation? _pending;
   private bool _autoscale;
   private bool _userViewport;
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
   public static readonly DependencyProperty RenderEmptyProperty=DependencyProperty.Register(nameof(RenderEmpty),typeof(bool),typeof(OperationPlot),new PropertyMetadata(false,DataChanged));
   public static readonly DependencyProperty PrioritizeInitialRenderProperty = DependencyProperty.Register(
      nameof(PrioritizeInitialRender), typeof(bool), typeof(OperationPlot), new PropertyMetadata(false));
   /// <summary>弹窗首帧在 Loaded 阶段准备；后续数据更新仍合并到后台队列。</summary>
   public bool PrioritizeInitialRender { get => (bool)GetValue(PrioritizeInitialRenderProperty); set => SetValue(PrioritizeInitialRenderProperty, value); }
   public static readonly DependencyProperty RequireControlForZoomProperty = DependencyProperty.Register(nameof(RequireControlForZoom), typeof(bool), typeof(OperationPlot), new PropertyMetadata(false));
   public bool RequireControlForZoom { get => (bool)GetValue(RequireControlForZoomProperty); set => SetValue(RequireControlForZoomProperty, value); }
   public static readonly DependencyProperty ShowConfigurationHeadingProperty=DependencyProperty.Register(nameof(ShowConfigurationHeading),typeof(bool),typeof(OperationPlot),new PropertyMetadata(true,DataChanged));
   public static readonly DependencyProperty ErrorTextProperty=DependencyProperty.Register(nameof(ErrorText),typeof(string),typeof(OperationPlot),new PropertyMetadata(""));
   public static readonly DependencyProperty UseBasicStyleWhenMissingConfigurationProperty=DependencyProperty.Register(nameof(UseBasicStyleWhenMissingConfiguration),typeof(bool),typeof(OperationPlot),new PropertyMetadata(false,ConfigurationBindingChanged));
   public PlotTypeDefinition? Configuration {get=>(PlotTypeDefinition?)GetValue(ConfigurationProperty);set=>SetValue(ConfigurationProperty,value);}
   public string ConfigurationId {get=>(string)GetValue(ConfigurationIdProperty);set=>SetValue(ConfigurationIdProperty,value);}
   internal string EffectiveConfigurationId => _resolvedId;
   public PlotTypeConfigurationService? ConfigurationService {get=>(PlotTypeConfigurationService?)GetValue(ConfigurationServiceProperty);set=>SetValue(ConfigurationServiceProperty,value);}
   public PlotViewportRequest? ViewportRequest {get=>(PlotViewportRequest?)GetValue(ViewportRequestProperty);set=>SetValue(ViewportRequestProperty,value);}
   public bool RenderEmpty {get=>(bool)GetValue(RenderEmptyProperty);set=>SetValue(RenderEmptyProperty,value);}
   public bool ShowConfigurationHeading {get=>(bool)GetValue(ShowConfigurationHeadingProperty);set=>SetValue(ShowConfigurationHeadingProperty,value);}
   public string ErrorText {get=>(string)GetValue(ErrorTextProperty);private set=>SetValue(ErrorTextProperty,value);}
   public bool UseBasicStyleWhenMissingConfiguration {get=>(bool)GetValue(UseBasicStyleWhenMissingConfigurationProperty);set=>SetValue(UseBasicStyleWhenMissingConfigurationProperty,value);}
   internal IReadOnlyDictionary<string,ScottPlot.IAxis>? ConfiguredAxes=>_renderer?.Axes;
   internal IReadOnlyList<HorizontalAxisTitles.Entry> HorizontalTitles => _renderer?.HorizontalTitles ?? [];
   internal static int CreatedCount { get; private set; }
   internal static int LiveCount { get; private set; }
   internal int DrawCount { get; private set; }
   public OperationPlot()
   {
      SetResourceReference(SurfaceProperty, "SurfaceBrush");
      SetResourceReference(AxisBrushProperty, "TextSecondaryBrush");
      SetResourceReference(LineBrushProperty, "AccentTextBrush");
      Loaded += OnLoaded;
      Unloaded += OnUnloaded;
      SizeChanged += (_, _) => Schedule(false);
      IsVisibleChanged += (_, _) => Schedule(false);
      DataContextChanged += (_, _) => { Release(); Schedule(true); };
   }

   protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
   {
      base.OnPreviewMouseWheel(e);
      HandleMouseWheel(e, Keyboard.Modifiers);
   }

   internal void HandleMouseWheel(MouseWheelEventArgs e, ModifierKeys modifiers)
   {
      // 截断隧道路由，避免 ScottPlot 和外层 ScrollViewer 同时消费一次滚轮。
      e.Handled = true;
      if (RequireControlForZoom && !modifiers.HasFlag(ModifierKeys.Control))
      {
         _scroller?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
         { RoutedEvent = Mouse.MouseWheelEvent, Source = _scroller });
         return;
      }
      if (_plot is not null) ZoomAt(e.Delta, _plot.GetPlotPixelPosition(e));
   }

   protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
   {
      base.OnPreviewMouseDown(e);
      if (_plot is not null && e.ChangedButton is MouseButton.Left or MouseButton.Right) _userViewport = true;
   }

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
      _plot.Refresh();
   }

   private void OnLoaded(object sender, RoutedEventArgs e)
   {
      BindConfiguration();
      DetachViewport();
      for (DependencyObject? ancestor = VisualTreeHelper.GetParent(this); ancestor is not null; ancestor = VisualTreeHelper.GetParent(ancestor))
      {
         if (ancestor is ScrollContentPresenter presenter) _viewport ??= presenter;
         if (ancestor is ScrollViewer scroller) { _scroller = scroller; break; }
      }
      if (_scroller is not null) _scroller.ScrollChanged += OnScroll;
      Schedule(true);
      // 新弹窗的内容尚未创建，不能让其首帧等待低优先级刷新队列。
      if (PrioritizeInitialRender && _plot is null) RenderPending();
   }
   private void OnUnloaded(object sender, RoutedEventArgs e)
   {
      if(_subscribedStore is not null)_subscribedStore.Changed-=StoreChanged;
      _subscribedStore=null;
      _bindingVersion++;
      _pending?.Abort(); _pending = null;
      DetachViewport(); Release();
   }
   private void DetachViewport()
   {
      if (_scroller is not null) _scroller.ScrollChanged -= OnScroll;
      _scroller = null; _viewport = null;
   }
   private void OnScroll(object sender, ScrollChangedEventArgs e) => Schedule(false);
   private bool InViewport()
   {
      if (!IsLoaded || !IsVisible || ActualWidth <= 0 || ActualHeight <= 0) return false;
      if (_viewport is null) return true;
      try { return TransformToAncestor(_viewport).TransformBounds(new Rect(RenderSize)).IntersectsWith(new Rect(_viewport.RenderSize)); }
      catch (InvalidOperationException) { return false; }
   }
   private void Release()
   {
      if (_plot is null) return;
      _plot.Plot.Clear(); Content = null;
      _plot.Plot.Dispose();
      _plot = null; LiveCount--;
      _renderer=null;
      _userViewport = false;
   }

   private static void ConfigurationBindingChanged(DependencyObject d,DependencyPropertyChangedEventArgs e)=>((OperationPlot)d).BindConfiguration();
   private async void BindConfiguration()
   {
      if(_subscribedStore is not null)_subscribedStore.Changed-=StoreChanged;
      _subscribedStore=null;_resolvedConfiguration=null;_configurationLoaded=false;ErrorText="";
      var version = ++_bindingVersion;
      if(!IsLoaded)return;
      var store=ConfigurationService;
      _resolvedId = ConfigurationId;
      if(store is null||ConfigurationId.Length == 0){if(Configuration is null&&ConfigurationId.Length>0)ErrorText="未提供曲线配置库。";Schedule(true);return;}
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
   private void StoreChanged(object? sender,PlotTypeChangedEventArgs e)
   {
      Dispatcher.BeginInvoke(new Action(()=>
      {
         if(!IsLoaded||sender!=_subscribedStore||(!e.AllTypesChanged&&e.ConfigId!=_resolvedId))return;
         ResolveConfiguration();UpdateConfigurationStatus();Schedule(true);
      }));
   }
   private void ResolveConfiguration()
   {
      _resolvedId = ConfigurationId;
      _resolvedConfiguration = _subscribedStore?.Find(_resolvedId);
   }
   private void UpdateConfigurationStatus() => ErrorText = _resolvedConfiguration is not null || _resolvedId.Length == 0 ? "" :
      UseBasicStyleWhenMissingConfiguration ? $"未配置 {_resolvedId}，当前使用基础样式" : $"找不到曲线类型：{_resolvedId}";
   private static void ViewportChanged(DependencyObject d,DependencyPropertyChangedEventArgs e)
   {
      var control=(OperationPlot)d;if(control._plot is null||e.NewValue is not PlotViewportRequest request)return;
      if(request.Scale==0){control._userViewport=false;control.Schedule(true);return;}
      foreach(var a in control._renderer?.Axes.Values??Enumerable.Empty<ScottPlot.IAxis>()){var center=(a.Min+a.Max)/2;var half=(a.Max-a.Min)*request.Scale/2;a.Range.Set(center-half,center+half);}
      control._userViewport=true;
      control._renderer?.ConstrainRanges();
      control._plot.Refresh();
   }

   public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(nameof(Series),
      typeof(IReadOnlyList<OperationCurveSeries>), typeof(OperationPlot), new PropertyMetadata(null, DataChanged));
   public static readonly DependencyProperty XLabelProperty = DependencyProperty.Register(nameof(XLabel), typeof(string), typeof(OperationPlot), new PropertyMetadata("", DataChanged));
   public static readonly DependencyProperty YLabelProperty = DependencyProperty.Register(nameof(YLabel), typeof(string), typeof(OperationPlot), new PropertyMetadata("", DataChanged));
   public static readonly DependencyProperty SurfaceProperty = DependencyProperty.Register(nameof(Surface), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.Transparent, ThemeChanged));
   public static readonly DependencyProperty AxisBrushProperty = DependencyProperty.Register(nameof(AxisBrush), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.Gray, ThemeChanged));
   public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(nameof(LineBrush), typeof(Brush), typeof(OperationPlot), new PropertyMetadata(Brushes.Transparent, ThemeChanged));
   public IReadOnlyList<OperationCurveSeries>? Series { get => (IReadOnlyList<OperationCurveSeries>?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
   public string XLabel { get => (string)GetValue(XLabelProperty); set => SetValue(XLabelProperty, value); }
   public string YLabel { get => (string)GetValue(YLabelProperty); set => SetValue(YLabelProperty, value); }
   public Brush Surface { get => (Brush)GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }
   public Brush AxisBrush { get => (Brush)GetValue(AxisBrushProperty); set => SetValue(AxisBrushProperty, value); }
   public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
   internal WpfPlot? PlotControl => _plot;
   private static void DataChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
   {
      var control = (OperationPlot)d;
      if (e.Property != SeriesProperty) control._userViewport = false;
      control.Schedule(!control._userViewport);
   }
   private static void ThemeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((OperationPlot)d).Schedule(false);
   private void Schedule(bool autoscale)
   {
      _autoscale |= autoscale;
      if (!IsLoaded || _pending is { Status: DispatcherOperationStatus.Pending }) return;
      // 配置异步完成或首次尺寸稍后就绪时，也优先完成放大图的首次绘制。
      var priority = PrioritizeInitialRender && _plot is null ? DispatcherPriority.Loaded : DispatcherPriority.Background;
      _pending = Dispatcher.BeginInvoke(priority, new Action(RenderPending));
   }
   private void RenderPending()
   {
      if (_pending is { Status: DispatcherOperationStatus.Pending }) _pending.Abort();
      _pending = null;
      if (!InViewport() || (!RenderEmpty && Series?.Count is not > 0)) { Release(); return; }
      if(Configuration is null&&ConfigurationId.Length>0&&_resolvedConfiguration is null
         && !(_configurationLoaded&&(_resolvedId.Length==0||UseBasicStyleWhenMissingConfiguration))){Release();return;}
      if(Configuration is null&&_resolvedConfiguration is null&&_renderer is not null)Release();
      var scale = _autoscale || _plot is null; _autoscale = false;
      if (_plot is null) { _plot = new WpfPlot(); Content = _plot; CreatedCount++; LiveCount++; }
      Draw(scale);
   }
   private static ScottPlot.Color Color(Brush brush) => brush is SolidColorBrush b
      ? new ScottPlot.Color(b.Color.R, b.Color.G, b.Color.B, b.Color.A) : ScottPlot.Colors.Transparent;
   private void Draw(bool autoscale)
   {
      if (_plot is null) return;
      var plot = _plot.Plot;
      if((Configuration??_resolvedConfiguration) is { } configuration)
      {
         if(PlotConfigurationRules.Validate(configuration) is { } error){ErrorText=error;return;}
         _renderer??=new ConfiguredPlotRenderer();
         _renderer.Draw(plot,configuration,Series??Array.Empty<OperationCurveSeries>(),Color(Surface),Color(AxisBrush),autoscale,ShowConfigurationHeading);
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
      _plot.Refresh();
      DrawCount++;
      OperationStartupMetrics.Mark("first-plot-drawn");
   }
}
