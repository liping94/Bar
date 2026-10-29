using System.Globalization;
using BarChip.Common.Models;

namespace BarChip.View.ViewModels;

/// <summary>
/// 结果展示只读取判档快照，不读取当前可变的分档配置。
/// </summary>
/// <param name="result">操作结果。</param>
public sealed class GradeResultPresentation(GradeMatchResult result)
    : BarChip.Share.Localization.LocalizedBindableBase
{
    /// <summary>
    /// 操作结果。
    /// </summary>
    public GradeMatchResult Result { get; } = result;
    /// <summary>
    /// 显示名称。
    /// </summary>
    public string DisplayName => Result.DisplayName;
    /// <summary>
    /// 当前值文本。
    /// </summary>
    public string ValueText => Result.Value?.ToString("G", CultureInfo.CurrentCulture) ?? "—";
    /// <summary>
    /// 匹配结果集合。
    /// </summary>
    public IReadOnlyList<GradeInfo> Matches => Result.Matches;
    /// <summary>
    /// 与当前数值匹配的档位区间。
    /// </summary>
    public IReadOnlyList<GradeInterval> MatchedIntervals => Result.MatchedIntervals;
    /// <summary>
    /// 当前结果是否不合格。
    /// </summary>
    public bool IsNG => Result.Status == GradeMatchStatus.NG;
    /// <summary>
    /// 当前规则是否匹配。
    /// </summary>
    public bool IsMatched => Result.Status == GradeMatchStatus.Matched;
    /// <summary>
    /// 是否需要用户处理。
    /// </summary>
    public bool NeedsAttention => Result.Status is GradeMatchStatus.Conflict or GradeMatchStatus.InvalidResult;
    /// <summary>
    /// 提示或日志消息。
    /// </summary>
    public string Message => Result.Message;
    /// <summary>
    /// 状态说明文本。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string StatusText => Result.Status switch
    {
        GradeMatchStatus.Matched => BarChip.Language.LangService.Instance.GetValue("UiBinned"),
        GradeMatchStatus.NG => "NG",
        GradeMatchStatus.Conflict => BarChip.Language.LangService.Instance.GetValue("UiRangeConflict"),
        _ => BarChip.Language.LangService.Instance.GetValue("UiInvalidData")
    };
}
