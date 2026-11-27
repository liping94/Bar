using System.Collections;
using System.Globalization;
using BarChip.Common.Models;
using BarChip.Flow.Operation;
using BarChip.View.Enums;

namespace BarChip.View.ViewModels.Operation;

/// <summary>结果表的一列；身份来自结果元数据和实际测量点，不依赖图表配置。</summary>
public sealed record OperationResultColumn(string Key, string MetricName, string Unit, string? PointName)
{
   public string Header
   {
      get
      {
         var metric = Language.LangService.Instance.TranslateDisplay(MetricName);
         var label = PointName is null ? metric : $"{PointName} · {metric}";
         return Unit.Length == 0 ? label : $"{label} / {Unit}";
      }
   }
}

/// <summary>
/// 一颗 Chip 在一个工位的结果行。只保留完成时的结果快照和身份，不持有料盒、图表或曲线。
/// </summary>
public sealed class OperationResultRowViewModel
{
   public OperationResultRowViewModel(OperationStationViewModel station, OperationBarViewModel bar,
      OperationChipMeasurement measurement)
   {
      // Capture 已冻结 Result；下一颗测试会创建新对象，因此这里无需再复制测量子集合。
      Result = measurement.Result;
      Time = Result.TestTime ?? DateTimeOffset.Now;
      StationId = station.Id;
      StationName = station.Name;
      BarId = bar.Id;
      BarName = bar.Name;
      Box = bar.Box;
      SlotNumber = bar.SlotNumber;
      ChipNumber = measurement.ChipNumber;
      Mode = bar.Mode;
      Passed = measurement.Passed;
      Grades = measurement.Grades;
      Qualification = measurement.Qualification;
      GradeResults = Grades.Select(grade => new GradeResultViewModel(grade)).ToArray();

      var pointNames = PointSourceCatalogue.Describe(station.Model.GetType())
         .SelectMany(source => PointSourceCatalogue.Points(station.Model, source))
         .GroupBy(point => point.PointId).ToDictionary(group => group.Key, group => group.First().Name);
      var columns = new List<OperationResultColumn>();
      foreach (var member in ResultExportMetadata.Describe(typeof(ResultItem)))
      {
         if (member.Collection is not { } collection)
         {
            // 没有采集的标量不创建占位列，避免固定 Po/Vf/波长掩盖真实结果结构。
            var value = GradeMetadata.Read(Result, member.Access);
            if (value is not null) AddValue(member.Key, member, null, value);
            continue;
         }

         var points = (collection.Read(Result) as IEnumerable)?.Cast<ResultPointBase>().ToArray() ?? [];
         for (var i = 0; i < points.Length; i++)
         {
            var point = points[i];
            var name = point is WavelengthDifferenceResult difference
               ? difference.RuleName : pointNames.GetValueOrDefault(point.PointId);
            if (string.IsNullOrWhiteSpace(name)) name = $"{collection.DisplayName} {i + 1}";
            AddValue($"{collection.Id}/{point.PointId:N}/{member.MetricId}", member, name,
               GradeMetadata.Read(point, member.Access));
         }
      }
      Columns = columns;

      void AddValue(string key, ResultExportMember member, string? pointName, object? value)
      {
         columns.Add(new(key, member.DisplayName, member.Unit, pointName));
         _values[key] = value;
      }
   }

   private readonly Dictionary<string, object?> _values = new();
   public DateTimeOffset Time { get; }
   public Guid StationId { get; }
   public string StationName { get; }
   public Guid BarId { get; }
   public string BarName { get; }
   public string Box { get; }
   public int SlotNumber { get; }
   public int ChipNumber { get; }
   public OperationMode Mode { get; }
   public bool? Passed { get; }
   public ResultItem Result { get; }
   public string Product => Result.ProductNo ?? "";
   public string Batch => Result.LotNo ?? "";
   public string Wafer => Result.WaferNo ?? "";
   public string Slot => $"{Box} / {SlotNumber:00}";
   public string Verdict => Passed is true ? "OK" : Passed is false ? "NG" : "未判定";
   public IReadOnlyList<GradeMatchResult> Grades { get; }
   public QualificationEvaluationResult? Qualification { get; }
   public IReadOnlyList<GradeResultViewModel> GradeResults { get; }
   public IReadOnlyList<OperationResultColumn> Columns { get; }

   /// <summary>缺少某个测量点的 Chip 显示空值，不读取曲线或其它 Chip 的数据。</summary>
   public string this[string key] => _values.TryGetValue(key, out var value) && value is not null
      ? value is IFormattable formatted ? formatted.ToString(null, CultureInfo.CurrentCulture) : value.ToString() ?? "—"
      : "—";

   internal object? Value(string key) => _values.GetValueOrDefault(key);

   [Language.LocalizedProperty]
   public string GradeSummary => GradeResults.Count == 0 ? "—" : string.Join(" · ",
      GradeResults.GroupBy(grade => grade.Result.Status).Select(group => group.Key switch
      {
         GradeMatchStatus.Matched => Language.LangService.Instance.Format("Ui0BinnedItems", group.Count()),
         GradeMatchStatus.NG => Language.LangService.Instance.Format("Ui0NGItems", group.Count()),
         GradeMatchStatus.Conflict => Language.LangService.Instance.Format("Ui0Conflicts", group.Count()),
         _ => Language.LangService.Instance.Format("Ui0InvalidItems", group.Count())
      }));
}
