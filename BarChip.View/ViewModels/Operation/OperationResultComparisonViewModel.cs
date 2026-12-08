using System.Globalization;
using System.Windows.Media;
using BarChip.Common.Models;
using BarChip.Language;
using BarChip.Share.Localization;
using BarChip.Share.Services;
using BarChip.View.Models.Operation;
using BarChip.View.Services.Operation;
using BarChip.View.Uc;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels.Operation;

public sealed partial class OperationResultComparisonViewModel : LocalizedBindableBase, IDialogResultable<bool>
{
   private static readonly HashSet<string> IdentityFields =
      ["$station", "$time", "$bar", "$chip", OperationResultFieldCatalogue.VerdictKey];
   private readonly Func<CancellationToken, Task<IReadOnlyList<ResultItem>>> _loadResults;
   private readonly INotificationService _notifications;
   private readonly SolidColorBrush? _passBrush, _failBrush, _neutralBrush;
   private readonly string _slot;
   private IReadOnlyDictionary<Guid, StationResult> _results = new Dictionary<Guid, StationResult>();
   private OperationResultComparisonStation? _baseline;
   private int _valueDifferences, _coverageDifferences, _qualificationDifferences, _pending;
   private bool _verdictDiffers;

   internal OperationResultComparisonViewModel(ResultItem anchor, BarTestRun run, string slot,
      IReadOnlyDictionary<Guid, IReadOnlyList<OperationResultColumn>> fields, OperationResultLayout? layout,
      OperationResultPalette palette, IReadOnlyList<ResultItem> results,
      Func<CancellationToken, Task<IReadOnlyList<ResultItem>>> loadResults,
      INotificationService? notifications = null)
   {
      _loadResults = loadResults;
      _notifications = notifications ?? GrowlNotificationService.Default;
      _passBrush = OperationResultColumns.ColorBrush(palette.PassColor);
      _failBrush = OperationResultColumns.ColorBrush(palette.FailColor);
      _neutralBrush = OperationResultColumns.ColorBrush(palette.NeutralColor);
      _slot = slot;
      Scope = $"{run.BarNo} / Chip {anchor.ChipNumber}";
      RunTime = run.StartedAt?.ToLocalTime();
      var duplicateNames = run.ExpectedStations.ToLookup(station => station.StationName, StringComparer.CurrentCultureIgnoreCase);
      Stations = run.ExpectedStations.Select(station =>
      {
         var name = duplicateNames[station.StationName].Count() > 1
            ? $"{station.StationName} · {station.StationId.ToString("N")[..8]}" : station.StationName;
         var columns = OperationResultFieldCatalogue.VisibleColumns(layout, station.StationId,
            fields.GetValueOrDefault(station.StationId) ?? [], palette)
            .Where(column => !IdentityFields.Contains(column.Field.Key)).ToArray();
         return new OperationResultComparisonStation(station.StationId, name, columns, UpdateStations);
      }).ToArray();
      _baseline = Stations.FirstOrDefault(station => station.Id == anchor.StationId);
      SetResults(results);
      UpdateStations();
   }

   public string Scope { get; }
   public DateTimeOffset? RunTime { get; }
   public IReadOnlyList<OperationResultComparisonStation> Stations { get; }
   public IReadOnlyList<OperationResultComparisonStation> SelectedStations { get; private set => SetProperty(ref field, value); } = [];
   public OperationResultComparisonStation? Baseline
   {
      get => _baseline;
      set
      {
         if (value is not null && SelectedStations.Contains(value) && SetProperty(ref _baseline, value)) Rebuild();
      }
   }
   public bool OnlyDifferences { get; set { if (SetProperty(ref field, value)) Rebuild(); } }
   public IReadOnlyList<OperationResultComparisonColumn> Columns { get; private set => SetProperty(ref field, value); } = [];
   public IReadOnlyList<OperationResultComparisonRow> Rows { get; private set => SetProperty(ref field, value); } = [];
   public bool CanCompare => SelectedStations.Count >= 2;
   public bool Result { get; set; }
   public Action? CloseAction { get; set; }

   [LocalizedProperty]
   public string Summary
   {
      get
      {
         if (!CanCompare) return LangService.Instance.GetValue("UiOperationCompareSelectTwo");
         var parts = new List<string>();
         Add(_valueDifferences, "UiOperationCompareValueCount");
         Add(_coverageDifferences, "UiOperationCompareCoverageCount");
         Add(_qualificationDifferences, "UiOperationCompareQualificationCount");
         if (_verdictDiffers) parts.Add(LangService.Instance.GetValue("UiOperationCompareVerdictChanged"));
         Add(_pending, "UiOperationComparePendingCount");
         return parts.Count > 0 ? string.Join("  ·  ", parts) : LangService.Instance.GetValue("UiOperationCompareSame");

         void Add(int count, string key)
         {
            if (count > 0) parts.Add(LangService.Instance.Format(key, count));
         }
      }
   }

   private void SetResults(IReadOnlyList<ResultItem> results)
   {
      _results = results.ToDictionary(result => result.StationId, result => new StationResult(result,
         OperationResultFieldCatalogue.Measurements(result).ToDictionary(entry => entry.Column.Key, entry => entry.Value),
         (result.Qualification?.Items ?? []).ToLookup(item => item.Target)));
   }

   private void UpdateStations()
   {
      var selected = Stations.Where(station => station.IsSelected).ToArray();
      var baseline = selected.Contains(_baseline) ? _baseline : selected.FirstOrDefault();
      SelectedStations = selected;
      _baseline = baseline;
      RaisePropertyChanged(nameof(Baseline));
      RaisePropertyChanged(nameof(CanCompare));
      Rebuild();
   }

   private void Rebuild()
   {
      if (!CanCompare)
      {
         Rows = [];
         Columns = [];
         RaisePropertyChanged(nameof(Summary));
         return;
      }

      // MaxBy 保留第一个并列工位。工位测点的身份始终包含工位 ID，复制得到的同名点也独立显示。
      var main = SelectedStations.MaxBy(station => station.Columns.Count)!;
      var definitions = main.Columns.Concat(SelectedStations.SelectMany(station => station.Columns))
         .DistinctBy(OperationResultComparisonColumn.KeyFor);
      var rows = SelectedStations.Select(station => (Station: station, Data: _results.GetValueOrDefault(station.Id),
         Columns: station.Columns.ToDictionary(OperationResultComparisonColumn.KeyFor))).ToArray();
      var baselineIndex = Array.FindIndex(rows, row => row.Station == _baseline);
      var baseline = baselineIndex >= 0 ? rows[baselineIndex].Data : null;
      var verdicts = rows.Where(row => row.Data is not null).Select(row => row.Data!.Result.Passed).Distinct().ToArray();
      _pending = rows.Count(row => row.Data is null);
      _verdictDiffers = verdicts.Length > 1;
      _valueDifferences = _coverageDifferences = _qualificationDifferences = 0;
      var visible = new List<OperationResultComparisonColumn>();
      var cells = rows.Select(_ => new Dictionary<(Guid?, string), OperationResultComparisonCell>()).ToArray();

      foreach (var definition in definitions)
      {
         var key = OperationResultComparisonColumn.KeyFor(definition);
         // 同一单值指标对齐后，各行仍使用本工位的列设置与测量快照。
         var configured = rows.Select(row => row.Columns.GetValueOrDefault(key)).ToArray();
         var values = rows.Select((row, index) => configured[index] is null
            ? null : ReadValue(row.Data, definition.Field.Key)).ToArray();
         var measured = values.Where(OperationResultFieldCatalogue.HasValue).Distinct().ToArray();
         var coverageDiffers = configured.Any(column => column is null) || (measured.Length > 0 &&
            rows.Where((row, index) => row.Data is not null && !OperationResultFieldCatalogue.HasValue(values[index])).Any());
         var valueDiffers = measured.Length > 1;
         var matches = rows.Select((row, index) => configured[index]?.Field.GradeTarget is { } target
            ? row.Data?.Qualification[target] : null).ToArray();
         var statuses = matches.Select(items => items is null ? OperationResultCellStatus.Default
            : OperationResultDisplayColumn.SummarizeQualification(items)).ToArray();
         var qualificationDiffers = statuses.Where(status => status != OperationResultCellStatus.Default).Distinct().Count() > 1;
         if (coverageDiffers) _coverageDifferences++;
         if (valueDiffers) _valueDifferences++;
         if (qualificationDiffers) _qualificationDifferences++;
         if (OnlyDifferences && !coverageDiffers && !valueDiffers && !qualificationDiffers) continue;

         var pointStation = SelectedStations.FirstOrDefault(station => station.Id == key.StationId);
         visible.Add(new(definition, pointStation?.Name));
         var basisValue = baselineIndex >= 0 ? values[baselineIndex] : null;
         for (var i = 0; i < rows.Length; i++)
         {
            if (rows[i].Data is null || configured[i] is not { } column) continue;
            var value = values[i];
            var delta = i != baselineIndex && valueDiffers && OperationResultFieldCatalogue.HasValue(value)
               && OperationResultFieldCatalogue.HasValue(basisValue) && !Equals(value, basisValue)
               ? DescribeDifference(value!, basisValue!) : null;
            var status = column.Setting.UseQualification ? statuses[i] : OperationResultCellStatus.Default;
            cells[i][key] = MakeCell(OperationResultFieldCatalogue.FormatValue(value), status, delta,
               matches[i] is { } items ? column.Describe(items) : null);
         }
      }

      Columns = visible;
      Rows = rows.Select((row, index) =>
      {
         var passed = row.Data?.Result.Passed;
         var verdict = row.Data is null ? MakeCell(LangService.Instance.GetValue("UiOperationComparePending"), OperationResultCellStatus.Unjudged)
            : MakeCell(passed switch { true => "OK", false => "NG", _ => LangService.Instance.GetValue("UiNotEvaluated") },
               passed switch { true => OperationResultCellStatus.Pass, false => OperationResultCellStatus.Fail, _ => OperationResultCellStatus.Unjudged },
               _verdictDiffers && index != baselineIndex && (baseline is null || passed != baseline.Result.Passed)
                  ? LangService.Instance.GetValue("UiOperationCompareVerdictChanged") : null);
         return new OperationResultComparisonRow(row.Station.Name, index == baselineIndex, row.Data?.Result.TestTime?.ToLocalTime(),
            verdict, cells[index]);
      }).ToArray();
      RaisePropertyChanged(nameof(Summary));
   }

   private object? ReadValue(StationResult? data, string key) => data is null ? null : key switch
   {
      "$slot" => _slot,
      "$product" => data.Result.ProductNo,
      "$batch" => data.Result.LotNo,
      OperationResultFieldCatalogue.BinningKey => data.Result.Rank,
      _ => data.Values.GetValueOrDefault(key)
   };

   private static string DescribeDifference(object value, object baseline)
   {
      if (value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal)
      {
         var difference = Convert.ToDouble(value, CultureInfo.InvariantCulture) - Convert.ToDouble(baseline, CultureInfo.InvariantCulture);
         if (double.IsFinite(difference) && difference != 0)
            return $"Δ {(difference > 0 ? "+" : "")}{difference.ToString("G6", CultureInfo.CurrentCulture)}";
      }
      return LangService.Instance.GetValue("UiOperationCompareValueChanged");
   }

   private OperationResultComparisonCell MakeCell(string text, OperationResultCellStatus status, string? delta = null, string? details = null) =>
      new(text, status, delta, details, status switch
      {
         OperationResultCellStatus.Pass => _passBrush,
         OperationResultCellStatus.Fail or OperationResultCellStatus.Invalid => _failBrush,
         OperationResultCellStatus.Unjudged => _neutralBrush,
         _ => null
      });

   [RelayCommand]
   private async Task RefreshAsync(CancellationToken token)
   {
      try
      {
         var results = await _loadResults(token);
         token.ThrowIfCancellationRequested();
         SetResults(results);
         Rebuild();
      }
      catch (OperationCanceledException) when (token.IsCancellationRequested) { }
      catch (Exception error) { ShowLoadError(error, _notifications); }
   }

   internal static void ShowLoadError(Exception error, INotificationService? notifications = null)
   {
      Serilog.Log.Error(error, "无法加载测试记录行对比");
      (notifications ?? GrowlNotificationService.Default).Error(LangService.Instance.GetValue("UiOperationCompareLoadFailed"));
   }

   [RelayCommand]
   internal void Close()
   {
      RefreshCommand.Cancel();
      CloseAction?.Invoke();
   }

   private sealed record StationResult(ResultItem Result, IReadOnlyDictionary<string, object?> Values,
      ILookup<GradeMetricTarget, QualificationMatchResult> Qualification);
}

public sealed class OperationResultComparisonStation : BindableBase
{
   private readonly Action _changed;

   internal OperationResultComparisonStation(Guid id, string name, IReadOnlyList<OperationResultDisplayColumn> columns, Action changed)
   {
      Id = id;
      Name = name;
      Columns = columns;
      _changed = changed;
   }

   internal Guid Id { get; }
   internal IReadOnlyList<OperationResultDisplayColumn> Columns { get; }
   public string Name { get; }
   public bool IsSelected { get; set { if (SetProperty(ref field, value)) _changed(); } } = true;
}

public sealed class OperationResultComparisonColumn(OperationResultDisplayColumn definition, string? stationName) : LocalizedBindableBase
{
   internal static (Guid? StationId, string FieldKey) KeyFor(OperationResultDisplayColumn column) =>
      (column.Field.PointName is null ? null : column.StationId, column.Field.Key);
   internal (Guid?, string) Key => KeyFor(definition);
   [LocalizedProperty]
   public string Header => stationName is null ? definition.Header : $"{stationName} · {definition.Header}";
   internal int Width => definition.Field.Width;
}

public sealed record OperationResultComparisonRow(string StationName, bool IsBaseline, DateTimeOffset? Time,
   OperationResultComparisonCell Verdict, IReadOnlyDictionary<(Guid?, string), OperationResultComparisonCell> Cells);

public sealed record OperationResultComparisonCell(string Text, OperationResultCellStatus Status,
   string? Delta, string? Details, SolidColorBrush? CustomForeground)
{
   public bool HasCustomForeground => CustomForeground is not null;
}
