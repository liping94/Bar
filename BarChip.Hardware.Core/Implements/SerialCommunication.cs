using System.IO.Ports;
using System.Text.RegularExpressions;
using BarChip.Hardware.Core.Interfaces;

namespace BarChip.Hardware.Core.Implements;

/// <summary>COM 字节传输，文本边界由仪器层处理。</summary>
public sealed class SerialCommunication : CommunicationBase
{
    private readonly SerialOption _option;
    private SerialPort? _port;

    public SerialCommunication(SerialOption option) : base(option)
    {
        if (!Regex.IsMatch(option.PortName?.Trim() ?? "", @"\ACOM[1-9][0-9]*\z", RegexOptions.IgnoreCase))
            throw new ArgumentException("请输入有效串口，例如 COM1。");
        if (option.BaudRate <= 0 || option.DataBits is < 5 or > 8)
            throw new ArgumentException("串口波特率或数据位无效。");
        if (!Enum.IsDefined(typeof(Parity), option.Parity)
            || !Enum.IsDefined(typeof(StopBits), option.StopBits) || option.StopBits == StopBits.None
            || !Enum.IsDefined(typeof(Handshake), option.Handshake))
            throw new ArgumentException("串口校验位、停止位或流控设置无效。");
        _option = option;
    }

    protected override void OpenCore()
    {
        _port = new SerialPort(_option.PortName.Trim(), _option.BaudRate, _option.Parity,
            _option.DataBits, _option.StopBits) { Handshake = _option.Handshake };
        _port.Open();
    }

    protected override void WriteCore(byte[] data, int timeout)
    {
        _port!.WriteTimeout = timeout;
        _port.Write(data, 0, data.Length);
    }

    protected override CommunicationReadResult ReadCore(byte[] buffer, int offset, int count, int timeout, byte? textTerminator)
    {
        _port!.ReadTimeout = timeout;
        return new(_port.Read(buffer, offset, count));
    }

    protected override void CloseCore()
    {
        var port = _port; _port = null;
        port?.Dispose();
    }
}
