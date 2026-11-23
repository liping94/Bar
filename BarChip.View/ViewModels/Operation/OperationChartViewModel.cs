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
   /// <summary>
   /// 当前扫描次数，从 1 开始。
   /// </summary>
   public int ScanNumber { get; init; } = 1;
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
   public IReadOnlyList<OperationCurveSeries> Series { get; set { if (SetProperty(ref field, value)) { RaisePropertyChanged(nameof(HasData)); RaisePropertyChanged(nameof(EmptyMessage)); } } } = Array.Empty<OperationCurveSeries>();
   /// <summary>
   /// 当前测量是否完成。
   /// </summary>
   public bool IsMeasurementComplete { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(EmptyMessage)); } }
   /// <summary>
   /// 没有内容时显示的提示。
   /// </summary>
   [Language.LocalizedProperty] public string EmptyMessage => IsMeasurementComplete ? Language.LangService.Instance.GetValue("UiNoChartDataReturnedCheckTheActionSData") : Language.LangService.Instance.GetValue("UiWaitingForData");
   /// <summary>
   /// 是否具有运行数据。
   /// </summary>
   public bool HasData => Series.Any(s => s.X.Length > 0 && s.X.Length == s.Y.Length);
   /// <summary>
   /// 复制当前选中项的数据。
   /// </summary>
   /// <returns>当前对象的副本。</returns>
   public OperationChartViewModel Copy() => new(Key, Title, Subtitle, XLabel, YLabel)
   { Series = Series, PlotTypes = PlotTypes, PlotConfigId = PlotConfigId, ActionId = ActionId, NodeId = NodeId, ScanNumber = ScanNumber,
     StationName = StationName, StationLabelColor = StationLabelColor,
     ComparisonEnabled = ComparisonEnabled, ComparisonName = ComparisonName, IsMeasurementComplete = IsMeasurementComplete, ConfigurationSnapshot = ConfigurationSnapshot?.Snapshot(), HistoricalConfiguration = HistoricalConfiguration?.Snapshot() };

}
