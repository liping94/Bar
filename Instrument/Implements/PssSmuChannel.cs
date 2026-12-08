using System.Globalization;

namespace Instrument.Implements;

/// <summary>PSS 的物理通道身份。型号协议确认后才声明可执行的源测能力。</summary>
public sealed class PssSmuChannel : SmuChannel
{
    /// <summary>登记通道物理号。内部标识只用于注册表去重，不发送给仪器。</summary>
    internal PssSmuChannel(PssSourceMeterBase instrument, int physicalNumber)
        : base(instrument, physicalNumber, physicalNumber.ToString(CultureInfo.InvariantCulture),
            FormattableString.Invariant($"physical:{physicalNumber}")) { }
}
