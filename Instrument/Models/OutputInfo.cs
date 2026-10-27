namespace Instrument.Models;

public class OutputInfo
{
    /// <summary>
    /// 初始化 OutputInfo 实例。
    /// </summary>
    public OutputInfo()
    {
        
    }
    /// <summary>
    /// 初始化 OutputInfo 实例。
    /// </summary>
    /// <param name="code">仪器操作状态码或异常代码。</param>
    /// <param name="message">仪器操作结果或错误消息。</param>
    public OutputInfo(int code, string message)
    {
        Code = code;
        Message = message;
    }
    /// <summary>
    /// 仪器操作状态码或异常代码。
    /// </summary>
    public int Code { get; set; } = 0;

    /// <summary>
    /// 仪器操作结果或错误消息。
    /// </summary>
    public string? Message { get; set; }
}
