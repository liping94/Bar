namespace BarChip.Hardware.Core.Interfaces;

/// <summary>一次完整交换的总预算，嵌套读写继承外层预算。</summary>
public sealed record CommandOptions
{
    public TimeSpan? Timeout { get; init; }
    public CancellationToken CancellationToken { get; init; }
    public int MaxResponseBytes { get; init; } = 16 * 1024 * 1024;
}
