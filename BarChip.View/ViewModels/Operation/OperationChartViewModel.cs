using BarChip.Common.Serialization;
using BarChip.Flow.Operation;
using BarChip.View.Services.Plots;
using BarChip.View.Models;

namespace BarChip.View.ViewModels.Operation;

/// <summary>
/// 初始化 OperationChartViewModel 实例。
/// </summary>
/// <param name="key">用于查找或绑定的键。</param>
/// <param name="title">标题。</param>
/// <param name="subtitle">副标题。</param>
/// <param name="xLabel">横坐标标签。</param>
/// <param name="yLabel">纵坐标标签。</param>
public sealed class OperationChartViewModel(string key, string title, string subtitle, string xLabel, string yLabel) : Share.Localization.LocalizedBindableBase
{
   /// <summary>
   /// 由动作、节点、扫描次数及测量点生成的运行图表键。
   /// </summary>
   public string Key { get; } = key;
   /// <summary>
   /// 标题。
   /// </summary>
   public string Title { get; } = title;
   /// <summary>图表所属工位的名称，与图表标题分开显示。</summary>
   public string StationName { get; init; } = "";
   /// <summary>工位名称标签的颜色，复制图表时一同保留。</summary>
   public string StationLabelColor { get; set => SetProperty(ref field, value); } = StationLabelColors.ForIndex(0);
   /// <summary>
   /// 副标题。
   /// </summary>
   public string Subtitle { get; } = subtitle;
   /// <summary>
   /// 横坐标标签。
   /// </summary>
   public string XLabel { get; } = xLabel;
   /// <summary>
   /// 纵坐标标签。
   /// </summary>
   public string YLabel { get; } = yLabel;
   /// <summary>
   /// 所属工位的曲线配置及其稳定类型身份。
   /// </summary>
   public PlotTypeConfigurationService? PlotTypes { get; init; }
   /// <summary>
   /// 图表所引用的曲线类型配置标识。
   /// </summary>
   public string PlotConfigId {get;set=>SetProperty(ref field,value);} = "";
   /// <summary>
   /// 动作目录中的稳定标识。
   /// </summary>
   public string ActionId { get; init; } = "";
   /// <summary>
   /// 流程节点标识。
   /// </summary>
   public Guid NodeId { get; init; }
   /// <summary>节点显示名；分组不解析标题，也不按 LIV 等业务名称判断。</summary>
   public string NodeName { get; init; } = "";
   public Guid? PointId { get; init; }
   public string PointName { get; init; } = "";
   public int PointPosition { get; init; }
   public bool IsSpectrum { get; init; }
   public bool IsOverlap => OverlapTraces is not null;
   /// <summary>
   /// 当前扫描次数，从 1 开始。
   /// </summary>
   public int ScanNumber { get; init; } = 1;
   /// <summary>最近实际采集顺序，用于各节点组独立跟随。</summary>
   public long AcquisitionOrder { get; internal set; }
   public OperationChartState AcquisitionState
   {
      get;
      internal set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(StatusText));
         RaisePropertyChanged(nameof(EmptyMessage));
         RaisePropertyChanged(nameof(AttentionMessage));
      }
   }
   public string AcquisitionError
   {
      get;
      internal set
      {
         if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(EmptyMessage)); RaisePropertyChanged(nameof(AttentionMessage)); }
      }
   } = "";
   /// <summary>卡片视口归属于图表实例，切换测量点不会串用缩放范围。</summary>
   public PlotViewportState Viewport { get; private set => SetProperty(ref field, value); } = new();
   internal void ResetViewport() => Viewport = new();
   [Language.LocalizedProperty]
   public string AttentionMessage => HasData && AcquisitionState is (OperationChartState.Failed or OperationChartState.Cancelled) ? EmptyMessage : "";
   [Language.LocalizedProperty]
   public string StatusText => Language.LangService.Instance.GetValue(AcquisitionState switch
   {
      OperationChartState.Acquiring => "UiChartAcquiring",
      OperationChartState.Completed => "UiChartCompleted",
      OperationChartState.Empty => "UiChartEmpty",
      OperationChartState.Failed => "UiChartFailed",
      OperationChartState.Cancelled => "UiChartCancelled",
      OperationChartState.Skipped => "UiChartSkipped",
      _ when IsMeasurementComplete => HasData ? "UiChartCompleted" : "UiChartEmpty",
      _ => "UiChartPending"
   });
   /// <summary>
   /// 是否允许参与曲线对比。
   /// </summary>
   public bool ComparisonEnabled { get; set; } = true;
   /// <summary>
   /// 对比类型名称。
   /// </summary>
   public string ComparisonName { get; set; } = "";
   /// <summary>
   /// 运行开始时捕获的配置快照。
   /// </summary>
   public PlotTypeDefinition? ConfigurationSnapshot { get; set; }
   /// <summary>
   /// 历史记录保留的曲线配置。
   /// </summary>
   public PlotTypeDefinition? HistoricalConfiguration { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 曲线系列配置集合。
   /// </summary>
   public IReadOnlyList<OperationCurveSeries> Series { get; set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(HasData)); RaisePropertyChanged(nameof(EmptyMessage)); RaisePropertyChanged(nameof(StatusText)); RaisePropertyChanged(nameof(AttentionMessage)); } } } = Array.Empty<OperationCurveSeries>();
   public IReadOnlyList<OperationOverlapTrace>? OverlapTraces
   {
      get;
      internal set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(HasData));
         RaisePropertyChanged(nameof(EmptyMessage));
         RaisePropertyChanged(nameof(StatusText));
         RaisePropertyChanged(nameof(AttentionMessage));
      }
   }
   /// <summary>
   /// 当前测量是否完成。
   /// </summary>
   public bool IsMeasurementComplete { get; set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(EmptyMessage)); RaisePropertyChanged(nameof(StatusText)); } } }
   /// <summary>
   /// 没有内容时显示的提示。
   /// </summary>
   [Language.LocalizedProperty] public string EmptyMessage => AcquisitionState switch
   {
      OperationChartState.Failed => AcquisitionError.Length > 0 ? AcquisitionError : StatusText,
      OperationChartState.Cancelled or OperationChartState.Skipped => StatusText,
      OperationChartState.Empty => Language.LangService.Instance.GetValue("UiNoChartDataReturnedCheckTheActionSData"),
      _ => IsMeasurementComplete ? Language.LangService.Instance.GetValue("UiNoChartDataReturnedCheckTheActionSData") : Language.LangService.Instance.GetValue("UiWaitingForData")
   };
   /// <summary>
   /// 是否具有运行数据。
   /// </summary>
   public bool HasData => (OverlapTraces?.Select(trace => trace.Curve) ?? Series)
      .Any(s => s.X.Length > 0 && s.X.Length == s.Y.Length);
   /// <summary>
   /// 复制当前选中项的数据。
   /// </summary>
   /// <returns>当前对象的副本。</returns>
   public OperationChartViewModel Copy() => CopyForStation(Key, StationName, StationLabelColor);

   /// <summary>
   /// 按指定工位和图表键复制当前图表卡片；采集曲线共享引用，配置快照独立复制，视口重置。
   /// </summary>
   public OperationChartViewModel CopyForStation(string key, string stationName, string stationLabelColor) => new(
      key, Title, Subtitle, XLabel, YLabel)
   {
      StationName = stationName,
      StationLabelColor = stationLabelColor,
      PlotTypes = PlotTypes,
      PlotConfigId = PlotConfigId,
      ActionId = ActionId,
      NodeId = NodeId,
      NodeName = NodeName,
      PointId = PointId,
      PointName = PointName,
      PointPosition = PointPosition,
      IsSpectrum = IsSpectrum,
      ScanNumber = ScanNumber,
      AcquisitionOrder = AcquisitionOrder,
      AcquisitionState = AcquisitionState,
      AcquisitionError = AcquisitionError,
      ComparisonEnabled = ComparisonEnabled,
      ComparisonName = ComparisonName,
      ConfigurationSnapshot = ConfigurationSnapshot?.Snapshot(),
      HistoricalConfiguration = HistoricalConfiguration?.Snapshot(),
      Series = Series,
      OverlapTraces = OverlapTraces,
      IsMeasurementComplete = IsMeasurementComplete
   };

}
