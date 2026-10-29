using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// 源表基类，具体型号负责注册自身固定通道。
/// </summary>
public abstract class SourceMeter : InstrumentBase, ISourceMeter
{
    private readonly Dictionary<string, ISmuChannel> _channels =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 创建源表基类
    /// </summary>
    /// <param name="options">配置选项。</param>
    protected SourceMeter(InstrumentOption options)
        : base(options)
    {
    }

    /// <summary>
    /// 共用横坐标的数值通道集合。
    /// </summary>
    public IReadOnlyCollection<ISmuChannel> Channels => _channels.Values.ToArray();

    /// <summary>
    /// 按通道名称取得源表通道接口。
    /// </summary>
    /// <param name="name">名称。</param>
    /// <returns>指定名称对应的源表通道。</returns>
    public ISmuChannel Channel(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("通道名称不能为空。", nameof(name));

        if (_channels.TryGetValue(name.Trim(), out var channel))
            return channel;

        throw new KeyNotFoundException($"仪表 {GetType().Name} 未定义通道 {name}。");
    }

    /// <summary>
    /// 注册一个由具体仪表型号提供的通道。
    /// </summary>
    /// <param name="channel">具体通道对象。</param>
    protected void RegisterChannel(ISmuChannel channel)
    {
        ArgumentNullException.ThrowIfNull(channel);

        if (!_channels.TryAdd(channel.Name, channel))
            throw new InvalidOperationException($"通道 {channel.Name} 已注册。");
    }

   
}
