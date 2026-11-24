using BarChip.View.Services.Diagnostics;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BarChip.View.Uc;
using BarChip.View.ViewModels;
using BarChip.View.ViewModels.Operation;
using Dialog = HandyControl.Controls.Dialog;

namespace BarChip.View.Views
{
   /// <summary>
   /// OperationView.xaml 的交互逻辑
   /// </summary>
   public partial class OperationView : UserControl
   {
      private bool _rendered;
      private int _generation;
      private static readonly DependencyPropertyDescriptor DialogClosedProperty =
         DependencyPropertyDescriptor.FromProperty(Dialog.IsClosedProperty, typeof(Dialog));
      private OperationViewModel? _chartPage;
      private Dialog? _chartDialog;
      private IInputElement? _chartReturnFocus;
      private bool _updatingChartLayout;
      /// <summary>
      /// 初始化 OperationView 实例。
      /// </summary>
      public OperationView()
      {
         OperationStartupMetrics.Mark("view-construction-start");
         InitializeComponent();
         DataContextChanged += (_, _) => { if (IsLoaded) ObserveChartPage(); };
         OperationStartupMetrics.Mark("view-construction-end");
      }
      /// <summary>
      /// 在控件加载后连接数据和界面事件。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void OnLoaded(object sender, RoutedEventArgs e)
      {
         ObserveChartPage();
         UpdateChartColumns();
         if (_rendered) QueueInitialization();
         else { CompositionTarget.Rendering -= OnFirstFrame; CompositionTarget.Rendering += OnFirstFrame; }
      }
      /// <summary>
      /// 在首帧完成后安排生产页初始化。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void OnFirstFrame(object? sender, EventArgs e)
      {
         if (!IsVisible || ActualWidth <= 0 || ActualHeight <= 0) return;
         CompositionTarget.Rendering -= OnFirstFrame;
         _rendered = true;
         OperationStartupMetrics.Mark("skeleton-frame");
         QueueInitialization();
      }
      /// <summary>
      /// 安排页面首帧之后的数据初始化。
      /// </summary>
      private void QueueInitialization()
      {
         var generation = _generation;
         Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
         {
            if (IsLoaded && generation == _generation && DataContext is OperationViewModel page)
               page.LoadedCommand.Execute(null);
         }));
      }
      /// <summary>
      /// 在控件卸载时断开数据和界面事件。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void OnUnloaded(object sender, RoutedEventArgs e)
      {
         _generation++;
         CompositionTarget.Rendering -= OnFirstFrame;
         DetachChartPage();
      }
      /// <summary>
      /// 订阅当前生产图表页面的状态变化。
      /// </summary>
      private void ObserveChartPage()
      {
         if (ReferenceEquals(_chartPage, DataContext)) return;
         DetachChartPage();
         _chartPage = DataContext as OperationViewModel;
         if (_chartPage is null) return;
         _chartPage.PropertyChanged += OnChartPageChanged;
         SynchronizeChartDialog();
      }
      /// <summary>
      /// 取消生产图表页面的状态订阅。
      /// </summary>
      private void DetachChartPage()
      {
         _chartPage?.CloseChartCommand.Execute(null);
         _chartDialog?.Close();
         if (_chartPage is not null) _chartPage.PropertyChanged -= OnChartPageChanged;
         _chartPage = null;
      }
      /// <summary>
      /// 在图表页面变化后同步弹窗内容。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void OnChartPageChanged(object? sender, PropertyChangedEventArgs e)
      {
         if (e.PropertyName == nameof(OperationViewModel.ExpandedChart)) SynchronizeChartDialog();
         if (e.PropertyName is nameof(OperationViewModel.StationGroupColumnCount)
             or nameof(OperationViewModel.ChartStationCount) or nameof(OperationViewModel.FocusedChartStation)) UpdateChartColumns();
      }
      /// <summary>
      /// 同步展开的图表弹窗。
      /// </summary>
      private void SynchronizeChartDialog()
      {
         var chart = _chartPage?.ExpandedChart;
         if (chart is null) { _chartDialog?.Close(); return; }
         if (_chartDialog?.Content is ExpandedChartView { DataContext: ExpandedChartViewModel current }
             && ReferenceEquals(current.Chart, chart)) return;

         var returnFocus = _chartReturnFocus ?? Keyboard.FocusedElement;
         _chartDialog?.Close();
         var model = new ExpandedChartViewModel(chart, chart.PlotTypes);
         var content = new ExpandedChartView { DataContext = model };
         _chartReturnFocus = returnFocus;
         _chartDialog = Dialog.Show(content, "HomePage");
         _chartDialog.HorizontalContentAlignment = HorizontalAlignment.Stretch;
         _chartDialog.VerticalContentAlignment = VerticalAlignment.Stretch;
         model.CloseAction = _chartDialog.Close;
         // IsClosed also covers a dialog closed before its first Loaded event.
         DialogClosedProperty.AddValueChanged(_chartDialog, OnChartDialogClosed);
      }
      /// <summary>
      /// 在图表弹窗关闭后清理放大状态。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void OnChartDialogClosed(object? sender, EventArgs e)
      {
         if (sender is not Dialog { IsClosed: true } dialog) return;
         DialogClosedProperty.RemoveValueChanged(dialog, OnChartDialogClosed);
         var content = (ExpandedChartView)dialog.Content;
         var model = (ExpandedChartViewModel)content.DataContext;
         model.CloseAction = null;
         content.DataContext = null;
         dialog.Content = null;
         if (!ReferenceEquals(_chartDialog, dialog)) return;
         _chartDialog = null;
         if (ReferenceEquals(_chartPage?.ExpandedChart, model.Chart)) _chartPage!.CloseChartCommand.Execute(null);
         var returnFocus = _chartReturnFocus;
         _chartReturnFocus = null;
         Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
         {
            if (IsLoaded && _chartDialog is null && returnFocus is UIElement { IsVisible: true, IsEnabled: true } previous)
               previous.Focus();
         }));
      }
      /// <summary>
      /// 根据图表区域宽度调整分栏。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void OnChartListSizeChanged(object sender, SizeChangedEventArgs e) => UpdateChartColumns();
      private void OnStationChartListSizeChanged(object sender, SizeChangedEventArgs e) => UpdateChartColumns();
      /// <summary>
      /// 更新图表分栏数。
      /// </summary>
      private void UpdateChartColumns()
      {
         if (_updatingChartLayout) return;
         _updatingChartLayout = true;
         try
         {
            if (DataContext is OperationViewModel page && ChartList.ActualWidth > 0)
               page.ChartColumnCount = Math.Clamp((int)((ChartList.ActualWidth - SystemParameters.VerticalScrollBarWidth) / 400), 1, 3);
            if (DataContext is OperationViewModel stationPage && StationChartList.ActualWidth > 0)
            {
               var availableWidth = Math.Max(1, StationChartList.ActualWidth - SystemParameters.VerticalScrollBarWidth);
               var charts = (stationPage.FocusedChartStation is { } focused ? new[] { focused } : stationPage.Stations.ToArray())
                  .SelectMany(s => s.Charts);
               var yAxes = charts.Select(c => c.ConfigurationSnapshot?.Axes.Count(a => a.Visible
                  && a.Direction == Models.PlotAxisDirection.Y) ?? 1).DefaultIfEmpty(1).Max();
               // 多轴图先保证绘图宽度，再换行；不能因为节点多就把图高压缩到不可读。
               var minimumWidth = 350 + Math.Max(0, yAxes - 1) * 24;
               stationPage.StationChartColumnCount = Math.Clamp((int)(availableWidth / minimumWidth), 1, 4);
               var chartWidth = availableWidth / stationPage.VisibleStationColumnCount / stationPage.StationGroupColumnCount - 60;
               var dataWidth = Math.Max(200, chartWidth - 90 - yAxes * 34);
               var stations = stationPage.FocusedChartStation is { } selected ? new[] { selected }
                  : stationPage.Stations.Where(s => s.ChartGroups.Count > 0).ToArray();
               var groupRows = stations.Select(s => s.ChartGroups.Chunk(stationPage.StationGroupColumnCount)
                  // 标题、点位选择和工具栏固定单行，所有组使用相同的标题高度。
                  .Select(_ => 47d).ToArray()).ToArray();
               var stationRows = stationPage.IsStationChartFocused ? 1 : (int)Math.Ceiling((double)stationPage.ChartStationCount / stationPage.VisibleStationColumnCount);
               var availableHeight = Math.Max(1, StationChartList.ActualHeight - 8);
               // 工位卡片有独立滚动区。节点再多也不把下一行工位推到所有节点之后。
               var panelHeight = Math.Max(310, Math.Floor(availableHeight / Math.Clamp(stationRows, 1, 2)));
               OperationLayout.SetStationPanelHeight(this, panelHeight);
               var bodyHeight = panelHeight - 42;
               var twoRowsOverhead = groupRows.Select(rows => rows.Take(2).Sum()).DefaultIfEmpty(94).Max();
               var visibleRows = groupRows.Any(rows => rows.Length > 1) && bodyHeight >= 440 + twoRowsOverhead ? 2 : 1;
               var overhead = groupRows.Select(rows => rows.Take(visibleRows).Sum()).DefaultIfEmpty(47).Max();
               var fittedHeight = (bodyHeight - overhead) / visibleRows;
               OperationLayout.SetChartPlotHeight(this, Math.Round(Math.Clamp(Math.Min(dataWidth * .62 + 58, fittedHeight), 220, 320)));
            }
         }
         finally { _updatingChartLayout = false; }
      }
      /// <summary>
      /// 在槽位控件加载后定位当前起始槽位。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void OnMagazineSlotLoaded(object sender, RoutedEventArgs e) => RevealMagazineStart((FrameworkElement)sender);
      /// <summary>
      /// 在槽位可见性变化后更新定位。
      /// </summary>
      /// <param name="sender">触发事件的对象。</param>
      /// <param name="e">事件参数。</param>
      private void OnMagazineSlotVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
      {
         if (e.NewValue is true) RevealMagazineStart((FrameworkElement)sender);
      }
      /// <summary>
      /// 将料盒起始槽位滚动到可见区域。
      /// </summary>
      /// <param name="slot">料盒槽位。</param>
      private void RevealMagazineStart(FrameworkElement slot)
      {
         if (slot.DataContext is not OperationBarViewModel { SlotNumber: 1 }) return;
         Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
         {
            if (slot.IsVisible && slot.ActualWidth > 0 && slot.ActualHeight > 0) slot.BringIntoView();
         }));
      }
      /// <summary>
      /// 在属性元数据变化后更新关联状态。
      /// </summary>
      /// <param name="e">事件参数。</param>
      protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
      {
         base.OnPropertyChanged(e);
         if (e.Property == OperationLayout.IsCompactProperty && e.NewValue is false && DataContext is OperationViewModel page)
         {
            if (page.IsMagazineExpanded) page.ToggleMagazineCommand.Execute(null);
            if (page.DockTab == 2) page.DockTab = 0;
         }
      }
   }
}
