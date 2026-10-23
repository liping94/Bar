using System.Globalization;
using BarChip.Common.Models;

namespace BarChip.View.ViewModels;

/// <summary>结果展示只读取判档快照，不读取当前可变的分档配置。</summary>
public sealed class GradeResultPresentation(GradeMatchResult result)
{
    public GradeMatchResult Result { get; } = result;
    public string DisplayName => Result.DisplayName;
    public string ValueText => Result.Value?.ToString("G", CultureInfo.CurrentCulture) ?? "—";
    public IReadOnlyList<GradeInfo> Matches => Result.Matches;
    public IReadOnlyList<GradeInterval> MatchedIntervals => Result.MatchedIntervals;
    public bool IsNG => Result.Status == GradeMatchStatus.NG;
    public bool IsMatched => Result.Status == GradeMatchStatus.Matched;
    public bool NeedsAttention => Result.Status is GradeMatchStatus.Conflict or GradeMatchStatus.InvalidResult;
    public string Message => Result.Message;
    public string StatusText => Result.Status switch
    {
        GradeMatchStatus.Matched => "已分档",
        GradeMatchStatus.NG => "NG",
        GradeMatchStatus.Conflict => "档位冲突",
        _ => "无效数据"
    };
}
