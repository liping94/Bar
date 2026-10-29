using System.IO.Ports;
using System.Text;
using System.Text.RegularExpressions;
using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// 基于 SerialPort 的 COM 文本通信。只传输文本，命令结束符由仪器层补齐。
/// </summary>
public sealed class SerialCommunication : ICommunication
{
    private readonly object _syncRoot = new();
    private readonly string _portName;
    private readonly SerialOption _option;
    private SerialPort? _port;
    private bool _disposed;

    /// <summary>
    /// 校验并保存串口参数；构造时不会占用端口。
    /// </summary>
    public SerialCommunication(SerialOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        _portName = option.PortName?.Trim().ToUpperInvariant() ?? "";
        if (!Regex.IsMatch(_portName, @"\ACOM[1-9][0-9]*\z"))
            throw new ArgumentException("请输入有效串口，例如 COM1。", nameof(option.PortName));
        if (option.BaudRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(option.BaudRate), "波特率必须大于 0。");
        if (option.DataBits is < 5 or > 8)
            throw new ArgumentOutOfRangeException(nameof(option.DataBits), "数据位须为 5–8。");
        if (option.Timeout <= 0)
            throw new ArgumentOutOfRangeException(nameof(option.Timeout), "通信超时时间必须大于 0。");
        if (!Enum.IsDefined(typeof(Parity), option.Parity))
            throw new ArgumentOutOfRangeException(nameof(option.Parity), "校验位无效。");
        if (!Enum.IsDefined(typeof(StopBits), option.StopBits) || option.StopBits == StopBits.None)
            throw new ArgumentOutOfRangeException(nameof(option.StopBits), "停止位无效。");
        if (!Enum.IsDefined(typeof(Handshake), option.Handshake))
            throw new ArgumentOutOfRangeException(nameof(option.Handshake), "流控方式无效。");
        _option = option;
    }

    /// <summary>获取串口当前是否打开。</summary>
    public bool IsConnected
    {
        get { lock (_syncRoot) return _port?.IsOpen == true; }
    }

    /// <summary>打开串口；失败时释放本次创建的端口对象，允许随后重试。</summary>
    public void Open()
    {
        lock (_syncRoot)
        {
            ThrowIfDisposed();
            if (_port?.IsOpen == true) return;
            CloseCore();
            var port = new SerialPort(_portName, _option.BaudRate, _option.Parity, _option.DataBits, _option.StopBits);
            try
            {
                port.Handshake = _option.Handshake;
                port.ReadTimeout = _option.Timeout;
                port.WriteTimeout = _option.Timeout;
                port.Encoding = Encoding.ASCII;
                port.NewLine = "\n";
                port.Open();
                _port = port;
            }
            catch (Exception exception)
            {
                port.Dispose();
                throw new InvalidOperationException($"无法打开 COM 串口[{_portName}]: {exception.Message}", exception);
            }
        }
    }

    /// <summary>原样写入命令，不额外追加换行。</summary>
    public void Write(string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        lock (_syncRoot) GetOpenPort().Write(command);
    }

    /// <summary>等待完整的 LF 结束响应；分段到达的数据由串口读取缓冲区保存。</summary>
    public string Read()
    {
        lock (_syncRoot) return GetOpenPort().ReadLine().Trim();
    }

    /// <summary>在同一把锁内完成发送和接收，避免并发查询取走彼此的响应。</summary>
    public string Query(string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        lock (_syncRoot)
        {
            var port = GetOpenPort();
            port.Write(command);
            return port.ReadLine().Trim();
        }
    }

    /// <summary>释放当前端口，之后可以再次 Open。</summary>
    public void Close()
    {
        lock (_syncRoot) CloseCore();
    }

    /// <summary>终止使用此对象；重复释放无副作用。</summary>
    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed) return;
            _disposed = true;
            CloseCore();
        }
    }

    private void CloseCore()
    {
        var port = _port;
        _port = null;
        port?.Dispose();
    }

    private SerialPort GetOpenPort()
    {
        ThrowIfDisposed();
        if (_port?.IsOpen != true)
            throw new InvalidOperationException("COM 串口未打开或已中断。");
        return _port;
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(SerialCommunication));
    }
}
