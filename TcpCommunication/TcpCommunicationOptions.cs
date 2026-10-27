namespace TcpCommunication;

/// <summary>
/// 表示 TCP 通信客户端的超时与重连配置。
/// </summary>
public sealed class TcpCommunicationOptions
{
    /// <summary>
    /// 获取或设置未单独指定时的默认响应超时时间。
    /// </summary>
    public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 获取或设置 TCP 断开后的最大自动重连次数。
    /// </summary>
    public int ReconnectAttempts { get; set; } = 3;

    /// <summary>
    /// 获取或设置每次重连之间的等待时间。
    /// </summary>
    public TimeSpan ReconnectDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// 检查配置的内容和引用是否有效。
    /// </summary>
    internal void Validate()
    {
        if (DefaultTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(DefaultTimeout),
                "默认响应超时时间必须大于零。");
        }

        if (ReconnectAttempts < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ReconnectAttempts),
                "自动重连次数不能小于零。");
        }

        if (ReconnectDelay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ReconnectDelay),
                "重连间隔不能小于零。");
        }
    }
}
