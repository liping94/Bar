using System.Collections;
using System.Globalization;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;
using BarChip.View.Models.Operation;
using BarChip.View.Services.Evaluation;
using BarChip.View.ViewModels.Operation;

namespace BarChip.View.Services.Operation;

/// <summary>统一声明记录区的基础字段、结果身份与合格指标映射。</summary>
internal static class OperationResultFieldCatalogue
{
   internal const string VerdictKey = "$verdict";
   internal const string BinningKey = "$binning";
   private static readonly IReadOnlyList<ResultFieldDefinition> Members = ResultMetadata.Fields(typeof(ResultItem));
   private static readonly ILookup<string, ResultFieldDefinition> PointMembers = Members.Where(member => member.Collection is not null)
      .ToLookup(member => member.Collection!.SourceId);
   private static readonly IReadOnlyList<OperationResultColumn> ScalarFields = Members
      .Where(member => member.Collection is null).Select(member => Measurement(member)).ToArray();

   private static readonly IReadOnlyList<OperationResultColumn> FixedFields =
   [
      new("$time", "UiTime", "", null, ResourceHeader: true, BindingPath: nameof(OperationResultRowViewModel.Time), Width: 85),
      new("$station", "CsvTemplateStation", "", null, ResourceHeader: true, BindingPath: nameof(OperationResultRowViewModel.StationName), Width: 100),
      new("$slot", "UiSlot", "", null, ResourceHeader: true, BindingPath: nameof(OperationResultRowViewModel.Slot), Width: 80),
      new("$bar", "Bar", "", null, BindingPath: nameof(OperationResultRowViewModel.BarName), Width: 85),
      new("$chip", "Chip", "", null, BindingPath: nameof(OperationResultRowViewModel.ChipNumber), Width: 55),
      new(VerdictKey, "UiEvaluation", "", null, ResourceHeader: true, Width: 85),
      new(BinningKey, "UiPropertyBinning", "", null, ResourceHeader: true, Width: 170)
   ];

   internal static IReadOnlyList<OperationResultColumn> CommonFields { get; } = FixedFields.Concat(
   [
      new("$product", "UiProductModel", "", null, ResourceHeader: true, BindingPath: nameof(OperationResultRowViewModel.Product), Width: 105),
      new("$batch", "UiBatch", "", null, ResourceHeader: true, BindingPath: nameof(OperationResultRowViewModel.Batch), Width: 105)
   ]).ToArray();

   internal static IReadOnlyList<OperationResultColumnSetting> DefaultCommon { get; } =
      FixedFields.Select(field => DefaultSetting(field)).ToArray();

   internal static OperationResultColumn Measurement(ResultFieldDefinition member, Guid? pointId = null, string? pointName = null)
   {
      var collectionId = member.Collection?.Id;
      var key = collectionId is null ? member.Key : $"{collectionId}/{pointId:N}/{member.MetricId}";
      var target = member.IsRuleMetric && (collectionId is null || pointId is not null && pointId != Guid.Empty)
         ? new GradeMetricTarget(member.MetricId, collectionId, pointId) : null;
      return new(key, member.DisplayName, member.Unit, pointName, target);
   }

   internal static IReadOnlyList<OperationResultColumn> StationFields(StationCondition station)
   {
      // 单值字段由 ResultItem 的特性发现，具体工位可按流程产出独立选列。
      var fields = new List<OperationResultColumn>(ScalarFields);
      var vfConditions = StationMeasurementCatalogue.VfConditionTitles(station);
      foreach (var source in PointSourceCatalogue.Describe(station.GetType()))
      {
         // 候选来自此工位已有的配置点，首条记录产生前即可选择。
         var points = source.Items(station)?.OfType<PointConditionBase>()
            .Where(point => point.PointId != Guid.Empty && point is not WavelengthDifferenceRule { IsEnabled: false })
            .ToArray() ?? [];
         for (var i = 0; i < points.Length; i++)
         foreach (var member in PointMembers[source.Id])
         {
            var point = points[i];
            var name = string.IsNullOrWhiteSpace(point.Name) ? $"{member.Collection!.DisplayName} {i + 1}" : point.Name;
            fields.Add(Measurement(member, point.PointId,
               StationMeasurementCatalogue.PointLabel(source.Id, point.PointId, name, vfConditions)));
         }
      }
      return fields.DistinctBy(field => field.Key).ToArray();
   }

   internal static OperationResultColumnSetting DefaultSetting(OperationResultColumn field) => new(field.Key,
      UseQualification: field.GradeTarget is not null);

   internal static IReadOnlyList<OperationResultDisplayColumn> VisibleColumns(OperationResultLayout? layout,
      Guid? stationId, IReadOnlyList<OperationResultColumn> stationFields, OperationResultPalette palette)
   {
      var columns = new List<OperationResultDisplayColumn>();
      AddColumns(layout?.CommonColumns ?? DefaultCommon, CommonFields, null);
      if (stationId is { } id && layout?.StationColumns?.GetValueOrDefault(id) is { } settings)
         AddColumns(settings, stationFields, id);
      return columns;

      void AddColumns(IReadOnlyList<OperationResultColumnSetting> settings, IReadOnlyList<OperationResultColumn> fields, Guid? scope)
      {
         var byKey = fields.ToDictionary(field => field.Key, StringComparer.Ordinal);
         foreach (var setting in settings)
            if (setting.IsVisible && byKey.GetValueOrDefault(setting.Key) is { } field)
               columns.Add(new(field, setting, palette, scope));
      }
   }

   /// <summary>在实时记录和数据库快照中使用同一结果字段身份。</summary>
   internal static IEnumerable<(OperationResultColumn Column, object? Value)> Measurements(ResultItem result,
      IReadOnlyDictionary<(string SourceId, Guid PointId), string?>? pointNames = null)
   {
      foreach (var member in Members)
      {
         if (member.Collection is not { } collection)
         {
            if (member.Read(result) is { } value) yield return (Measurement(member), value);
            continue;
         }

         var points = (collection.Read(result) as IEnumerable)?.Cast<ResultPointBase>().ToArray() ?? [];
         for (var i = 0; i < points.Length; i++)
         {
            var point = points[i];
            var name = point is WavelengthDifferenceResult difference
               ? difference.RuleName : pointNames?.GetValueOrDefault((collection.SourceId, point.PointId));
            if (string.IsNullOrWhiteSpace(name)) name = $"{collection.DisplayName} {i + 1}";
            yield return (Measurement(member, point.PointId, name), member.Read(point));
         }
      }
   }

   internal static bool HasValue(object? value) => value switch
   {
      null => false,
      double number => double.IsFinite(number),
      float number => float.IsFinite(number),
      _ => true
   };

   internal static string FormatValue(object? value) => !HasValue(value) ? "—" : value switch
   {
      IFormattable formatted => formatted.ToString(null, CultureInfo.CurrentCulture),
      _ => value?.ToString() ?? "—"
   };
}
