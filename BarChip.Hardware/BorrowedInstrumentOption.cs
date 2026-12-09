using BarChip.Hardware.Core.Interfaces;

namespace BarChip.Hardware;

/// <summary>
/// 运行时内部配置：把已打开连接的借用适配器交给驱动，避免重复连接。
/// 不保存到配置文件；底层连接仍由 HardwareRuntimeService 负责释放。
/// </summary>
internal sealed class BorrowedInstrumentOption : InstrumentOption
{
    private readonly ICommunication _connection;

    public BorrowedInstrumentOption(ICommunication connection, InstrumentConnectionMode mode)
    {
        _connection = connection ?? throw new ArgumentNullException(nameof(connection));
        ConnectionMode = mode;
        Timeout = connection.DefaultTimeout;
    }

    public override InstrumentConnectionMode ConnectionMode { get; }

    public override bool CanRecreateCommunication => false;

    protected override ICommunication CreateCommunication()
    {
        if (!_connection.IsConnected)
            throw new InvalidOperationException("共享连接未打开，请先连接设备。");
        return _connection;
    }
}
