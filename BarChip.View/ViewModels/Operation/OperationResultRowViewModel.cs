using BarChip.Flow.Operation;
using BarChip.Common.Models;
using BarChip.View.Enums;

namespace BarChip.View.ViewModels.Operation;

/// <summary>
/// 生产页展示和导出使用的测量结果行。
/// </summary>
/// <param name="Time">当前记录的时间。</param>
/// <param name="StationId">工位的稳定标识。</param>
/// <param name="StationName">工位名称。</param>
/// <param name="Bar">Bar 记录。</param>
/// <param name="ChipNumber">芯片编号。</param>
/// <param name="Mode">执行或显示模式。</param>
/// <param name="Product">产品信息。</param>
/// <param name="Batch">生产批次。</param>
/// <param name="Wafer">晶圆信息。</param>
/// <param name="Measurement">测量结果。</param>
/// <param name="Charts">图表集合。</param>
public sealed record OperationResultRowViewModel(DateTimeOffset Time, Guid StationId, string StationName,
   OperationBarViewModel Bar, int ChipNumber, OperationMode Mode, string Product, string Batch, string Wafer,
   OperationChipMeasurement Measurement, IReadOnlyList<OperationChartViewModel> Charts)
{
   /// <summary>
   /// Bar 名称。
   /// </summary>
   public string BarName { get; } = Bar.Name;
   /// <summary>
   /// 料盒槽位。
   /// </summary>
   public string Slot => $"{Bar.Box} / {Bar.SlotLabel}";
   /// <summary>
   /// 测试判定。
   /// </summary>
   public string Verdict => Measurement.Passed is true ? "OK" : Measurement.Passed is false ? "NG" : "未判定";
   /// <summary>
   /// 功率。
   /// </summary>
   public string Power => Measurement.Power?.ToString("F3") ?? "—";
   /// <summary>
   /// 电压。
   /// </summary>
   public string Voltage => Measurement.Voltage?.ToString("F3") ?? "—";
   /// <summary>
   /// 波长。
   /// </summary>
   public string Wavelength => Measurement.Wavelength?.ToString("F2") ?? "—";
   /// <summary>
   /// 参数分档结果集合。
   /// </summary>
   public IReadOnlyList<GradeResultViewModel> GradeResults { get; } = Measurement.Grades.Select(g => new GradeResultViewModel(g)).ToArray();
   /// <summary>
   /// 参数分档结果摘要。
   /// </summary>
   [Language.LocalizedProperty] public string GradeSummary => GradeResults.Count == 0 ? "—" : string.Join(" · ",
      GradeResults.GroupBy(g => g.Result.Status).Select(group => group.Key switch
      {
         GradeMatchStatus.Matched => Language.LangService.Instance.Format("Ui0BinnedItems", group.Count()),
         GradeMatchStatus.NG => Language.LangService.Instance.Format("Ui0NGItems", group.Count()),
         GradeMatchStatus.Conflict => Language.LangService.Instance.Format("Ui0Conflicts", group.Count()),
         _ => Language.LangService.Instance.Format("Ui0InvalidItems", group.Count())
      }));
}
