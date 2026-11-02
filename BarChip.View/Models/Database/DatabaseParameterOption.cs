namespace BarChip.View.Models.Database;

/// <summary>下拉项的持久化值与显示资源。</summary>
public sealed record DatabaseParameterOption(string Value, string LabelKey, string Detail = "");
