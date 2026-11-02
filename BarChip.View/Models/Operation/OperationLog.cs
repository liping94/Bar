namespace BarChip.View.Models.Operation;

/// <summary>
/// 生产运行日志。
/// </summary>
/// <param name="Time">当前记录的时间。</param>
/// <param name="Station">工位。</param>
/// <param name="Message">提示或日志消息。</param>
public sealed record OperationLog(DateTimeOffset Time, string Station, string Message);
