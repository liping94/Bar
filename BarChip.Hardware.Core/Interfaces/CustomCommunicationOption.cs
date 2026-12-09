using BarChip.Hardware.Core.Implements;

namespace BarChip.Hardware.Core.Interfaces;

/// <summary>允许外部调用方注入自定义通信通道或通信工厂，以适配自研传输、第三方 VISA 或测试替身。</summary>
public sealed class CustomCommunicationOption : InstrumentOption
{
    private readonly Func<ICommunication>? _communicationFactory;
    private readonly ICommunication? _communication;

    /// <summary>使用工厂创建自定义通信配置，支持通过 <see cref="InstrumentBase.Reconnect"/> 重建连接。</summary>
    /// <param name="connectionMode">此通信通道所代表的接口类型，用于驱动能力校验和协议握手。</param>
    /// <param name="communicationFactory">每次创建通信通道时调用的工厂委托。</param>
    /// <param name="timeout">通信默认超时时间，单位 ms。</param>
    public CustomCommunicationOption(
        InstrumentConnectionMode connectionMode,
        Func<ICommunication> communicationFactory,
        int timeout = 3000)
    {
        if (!Enum.IsDefined(typeof(InstrumentConnectionMode), connectionMode))
            throw new ArgumentOutOfRangeException(nameof(connectionMode), "配置的连接接口无效。");
        _communicationFactory = communicationFactory ?? throw new ArgumentNullException(nameof(communicationFactory));
        ConnectionMode = connectionMode;
        Timeout = timeout;
    }

    /// <summary>注入已构建的单个通信实例（不支持在驱动内重建，适合测试替身或外部托管通道）。</summary>
    /// <param name="connectionMode">此通信通道所代表的接口类型。</param>
    /// <param name="communication">自定义通信实例。</param>
    /// <param name="timeout">通信默认超时时间，单位 ms。</param>
    public CustomCommunicationOption(
        InstrumentConnectionMode connectionMode,
        ICommunication communication,
        int timeout = 3000)
    {
        if (!Enum.IsDefined(typeof(InstrumentConnectionMode), connectionMode))
            throw new ArgumentOutOfRangeException(nameof(connectionMode), "配置的连接接口无效。");
        _communication = communication ?? throw new ArgumentNullException(nameof(communication));
        ConnectionMode = connectionMode;
        Timeout = timeout;
    }

    /// <inheritdoc />
    public override InstrumentConnectionMode ConnectionMode { get; }

    /// <inheritdoc />
    public override bool CanRecreateCommunication => _communicationFactory is not null;

    /// <inheritdoc />
    protected internal override ICommunication CreateCommunication()
        => _communicationFactory is not null
            ? _communicationFactory() ?? throw new InvalidOperationException("自定义通信工厂返回了空实例。")
            : _communication!;
}
