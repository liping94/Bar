using BarChip.Hardware.Core.Interfaces;

namespace BarChip.Hardware.Core.Implements;

/// <summary>统一校验公共配置，由具体配置类型创建通信对象。</summary>
public static class CommunicationFactory
{
    /// <summary>创建通信对象；此步骤不会主动打开连接。</summary>
    public static ICommunication Create(InstrumentOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        if (option.Timeout <= 0)
            throw new ArgumentOutOfRangeException(nameof(option.Timeout), "通信超时时间必须大于 0。");
        if (!Enum.IsDefined(typeof(InstrumentConnectionMode), option.ConnectionMode))
            throw new ArgumentException("配置的连接接口无效。", nameof(option));
        return option.CreateCommunication()
            ?? throw new InvalidOperationException("连接配置未创建通信对象。");
    }
}
