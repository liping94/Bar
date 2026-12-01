namespace BarChip.Hardware.Core.Implements;

/// <summary>
/// 仪表操作异常基类。
/// </summary>
public class InstrumentException : Exception
{
    /// <summary>
    /// 创建仪表操作异常。
    /// </summary>
    /// <param name="message">错误说明。</param>
    public InstrumentException(string message) : base(message)
    {
    }

    /// <summary>
    /// 创建带内部异常的仪表操作异常。
    /// </summary>
    /// <param name="message">错误说明。</param>
    /// <param name="innerException">导致当前异常的内部异常。</param>
    public InstrumentException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// 仪表通信异常。
/// </summary>
public sealed class InstrumentCommunicationException : InstrumentException
{
    /// <summary>
    /// 创建仪表通信异常。
    /// </summary>
    /// <param name="message">错误说明。</param>
    /// <param name="innerException">底层通信异常。</param>
    public InstrumentCommunicationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// 仪表命令执行异常。
/// </summary>
public sealed class InstrumentCommandException : InstrumentException
{
    /// <summary>
    /// 创建仪表命令执行异常。
    /// </summary>
    /// <param name="message">错误说明。</param>
    public InstrumentCommandException(string message) : base(message)
    {
    }
}

/// <summary>
/// 仪表未连接异常。
/// </summary>
public sealed class InstrumentNotConnectedException : InstrumentException
{
    /// <summary>
    /// 创建仪表未连接异常。
    /// </summary>
    public InstrumentNotConnectedException()
        : base("仪表尚未连接")
    {
    }
}
