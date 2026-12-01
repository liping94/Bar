namespace BarChip.View.Models.Operation;

/// <summary>同一范围内的一列显示设置，字段身份由候选目录提供。</summary>
public sealed record OperationResultColumnSetting(string Key, bool IsVisible = true, string? Alias = null,
   bool UseQualification = false);

/// <summary>随型号保存。公共列与各工位的结果列分别排序。</summary>
public sealed record OperationResultLayout(OperationResultColumnSetting[]? CommonColumns,
   Dictionary<Guid, OperationResultColumnSetting[]>? StationColumns = null)
{
   internal OperationResultLayout? Normalize()
   {
      static OperationResultColumnSetting[] Clean(IEnumerable<OperationResultColumnSetting> columns) =>
         columns.Where(column => !string.IsNullOrWhiteSpace(column?.Key)).DistinctBy(column => column.Key).ToArray();

      var common = CommonColumns is null ? null : Clean(CommonColumns);
      var stations = StationColumns?.Where(pair => pair.Key != Guid.Empty && pair.Value is not null)
         .Select(pair => (pair.Key, Columns: Clean(pair.Value))).Where(pair => pair.Columns.Length > 0)
         .ToDictionary(pair => pair.Key, pair => pair.Columns);
      return common is null && (stations is null || stations.Count == 0) ? null
         : new(common, stations is { Count: > 0 } ? stations : null);
   }

   internal static bool SameLayout(OperationResultLayout? left, OperationResultLayout? right)
   {
      if (left is null || right is null) return left is null && right is null;
      if (left.CommonColumns is null || right.CommonColumns is null)
      {
         if (left.CommonColumns is not null || right.CommonColumns is not null) return false;
      }
      else if (!left.CommonColumns.SequenceEqual(right.CommonColumns)) return false;

      var stations = left.StationColumns;
      return (stations?.Count ?? 0) == (right.StationColumns?.Count ?? 0) &&
         (stations is null || stations.All(pair => right.StationColumns?.GetValueOrDefault(pair.Key) is { } columns
            && pair.Value.SequenceEqual(columns)));
   }
}

/// <summary>本机用户统一使用的记录字体色。空值跟随主题。</summary>
public sealed record OperationResultPalette(string? PassColor = null, string? FailColor = null, string? NeutralColor = null)
{
   internal static bool ValidColor(string? text) => string.IsNullOrWhiteSpace(text)
      || (text.Length == 7 && text[0] == '#' && text.Skip(1).All(Uri.IsHexDigit));

   internal OperationResultPalette Normalize() => new(NormalizeColor(PassColor), NormalizeColor(FailColor), NormalizeColor(NeutralColor));

   internal static string? NormalizeColor(string? text) => string.IsNullOrWhiteSpace(text) || !ValidColor(text.Trim())
      ? null : text.Trim().ToUpperInvariant();
}
