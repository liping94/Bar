namespace BarChip.View.ViewModels.Flow;

/// <summary>
/// 流程试运行的日志记录。
/// </summary>
/// <param name="Timestamp">事件发生时间。</param>
/// <param name="Level">日志级别。</param>
/// <param name="Message">提示或日志消息。</param>
/// <param name="Detail">详细信息。</param>
public sealed class FlowRunLogItemViewModel(DateTimeOffset timestamp, string level, string message, string? detail) : Share.Localization.LocalizedBindableBase
{
    public DateTimeOffset Timestamp { get; } = timestamp;
    public string Level { get; } = level;
    public string Message { get; } = message;
    public string? Detail { get; } = detail;
    /// <summary>
    /// 文本内容。
    /// </summary>
    [Language.LocalizedProperty]
    public string Text => $"{Timestamp:HH:mm:ss.fff} [{Level}] {Language.LangService.Instance.TranslateMessage(Message)}"
        + (Detail is null ? "" : "\n" + Language.LangService.Instance.TranslateMessage(Detail));
}
