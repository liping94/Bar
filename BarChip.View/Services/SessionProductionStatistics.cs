using BarChip.View.Enums;
using BarChip.View.ViewModels;

namespace BarChip.View.Services;

public sealed record ProductionSummary(int CompletedBars, int TotalChips, int OkChips, int NgChips, int UnjudgedChips)
{
    public string Yield => OkChips + NgChips == 0 ? "—" : $"{100d * OkChips / (OkChips + NgChips):F1}%";
}

/// <summary>Only the current page session is counted. No database access or automatic ResultItem writes.</summary>
internal sealed class SessionProductionStatistics
{
    private readonly List<(OperationResultRow Row, Guid[] Expected)> _events = new();
    private readonly Dictionary<Guid, DateTimeOffset> _completed = new();

    public void Append(OperationResultRow row, IEnumerable<Guid> expectedStations)
        => _events.Add((row, expectedStations.ToArray()));

    public void MarkBarCompleted(Guid barId, DateTimeOffset time) => _completed.TryAdd(barId, time);

    public Task<ProductionSummary> QueryAsync(DateTimeOffset start, DateTimeOffset end)
    {
        if (end <= start) throw new ArgumentException("统计结束时间必须晚于开始时间。");
        var grouped = _events.Where(e => e.Row.Time >= start && e.Row.Time < end)
            .OrderBy(e => e.Row.Time).GroupBy(e => (e.Row.Bar.Id, e.Row.ChipNumber)).ToArray();
        var ok = 0; var ng = 0; var unjudged = 0;
        foreach (var group in grouped)
        {
            var last = group.Last();
            var stations = group.GroupBy(e => e.Row.StationId).ToDictionary(g => g.Key, g => g.Last().Row.Measurement.Passed);
            bool? passed = last.Row.Mode == OperationMode.Independent ? last.Row.Measurement.Passed :
                last.Expected.Length == 0 || last.Expected.Any(id => !stations.ContainsKey(id)) ? null :
                last.Expected.Any(id => stations[id] == false) ? false :
                last.Expected.All(id => stations[id] == true) ? true : null;
            if (passed == true) ok++; else if (passed == false) ng++; else unjudged++;
        }
        return Task.FromResult(new ProductionSummary(_completed.Values.Count(t => t >= start && t < end), grouped.Length, ok, ng, unjudged));
    }
}
