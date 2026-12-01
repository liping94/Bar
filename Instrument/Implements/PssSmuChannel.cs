using System.Globalization;

namespace Instrument.Implements;

/// <summary>PSS 通用测量通道的基类。具体协议实现使用整数通道号。</summary>
public abstract class PssSmuChannel : SmuChannel
{
    public int ChannelIndex { get; }

    protected PssSmuChannel(PssSourceMeterBase instrument, int channelIndex)
        : base(instrument, FormattableString.Invariant($"ch{channelIndex}"),
            channelIndex.ToString(CultureInfo.InvariantCulture))
    {
        // 字符串由基类用于注册和结果标识；设备指令使用原始整数。
        ChannelIndex = channelIndex;
    }
}
