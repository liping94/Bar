using System.ComponentModel;

namespace Instrument.Types;

public enum ConnectMode
{
    [Description("串口连接")]
    Serial,
    [Description("网口连接")]
    Lan
}