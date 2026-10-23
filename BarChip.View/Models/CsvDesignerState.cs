using FileOperation.Csv;

namespace BarChip.View.Models;

public sealed class CsvDesignerState
{
    public int Version { get; set; } = 1;
    public CsvProfile Profile { get; set; } = new();
    public bool IsAggregate { get; set; } = true;
    public int ResultCount { get; set; } = 3;
    public Dictionary<string, string?> HeaderConditions { get; set; } = new(StringComparer.Ordinal);
}

public sealed record CsvChoice<T>(T Value, string Label);

public sealed record CsvPreviewHeading(string Letter, string Header, string Group, bool Side);
