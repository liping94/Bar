using Instrument.Interfaces;

namespace Instrument.Implements;

/// <summary>
/// 仪表通信基类，统一管理通信连接和命令发送。
/// </summary>
public abstract class InstrumentBase : IInstrument
{
    private readonly object _syncRoot = new();
    private bool _disposed;

    /// <summary>
    /// 创建仪表基类。
    /// </summary>
    /// <param name="options"></param>
    /// <exception cref="ArgumentNullException"></exception>
    protected InstrumentBase(InstrumentOptions options)
        : this(CommunicationFactory.Create(options))
    {
    }

    /// <summary>
    /// 使用指定通信对象创建仪表基类。
    /// </summary>
    /// <param name="communication">底层通信对象。</param>
    protected InstrumentBase(ICommunication communication)
    {
        Communication = communication ?? throw new ArgumentNullException(nameof(communication));
        Commands = new CommandExecutor(this);
    }

    /// <summary>
    /// 获取仪表使用的通信对象。
    /// </summary>
    protected ICommunication Communication { get; }

    protected virtual string CommandTerminator => "\n";

    /// <summary>
    /// 获取通信连接是否已经打开。
    /// </summary>
    public bool IsConnected => Communication.IsConnected;

    /// <summary>
    /// 获取统一命令执行入口。
    /// </summary>
    public ICommandExecutor Commands { get; }

    /// <summary>
    /// 打开通信连接。
    /// </summary>
    public void Open()
    {
        ThrowIfDisposed();

        lock (_syncRoot)
        {
            if (!Communication.IsConnected)
                Communication.Open();
        }
    }

    /// <summary>
    /// 关闭通信连接。
    /// </summary>
    public void Close()
    {
        if (_disposed)
            return;

        lock (_syncRoot)
            Communication.Close();
    }

    /// <summary>
    /// 释放通信资源。
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        lock (_syncRoot)
        {
            if (_disposed)
                return;

            Communication.Dispose();
            _disposed = true;
        }

        GC.SuppressFinalize(this);
    }


    internal string ReadCommand()
    {
        lock (_syncRoot)
        {
            EnsureConnected();
            try
            {
                return Communication.Read();
            }
            catch (Exception exception)
            {
                throw new InstrumentCommunicationException("读取仪表响应失败。", exception);
            }
        }
    }

    internal void ExecuteCommand(string command)
    {
        ValidateCommand(command, nameof(command));

        lock (_syncRoot)
        {
            EnsureConnected();
            try
            {
                Communication.Write(NormalizeCommand(command));
            }
            catch (Exception exception)
            {
                throw new InstrumentCommunicationException("发送仪表命令失败。", exception);
            }
        }
    }

    internal string QueryCommand(string command)
    {
        ValidateCommand(command, nameof(command));

        lock (_syncRoot)
        {
            EnsureConnected();
            try
            {
                var response = Communication.Query(NormalizeCommand(command));
                if (response is null)
                    throw new InstrumentCommunicationException(
                        "仪表返回了空响应。",
                        new InvalidOperationException());

                return response.Trim();
            }
            catch (InstrumentException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new InstrumentCommunicationException("读取仪表响应失败。", exception);
            }
        }
    }


    private void EnsureConnected()
    {
        ThrowIfDisposed();
        if (!Communication.IsConnected)
            throw new InstrumentNotConnectedException();
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(GetType().Name);
    }

    private static void ValidateCommand(string command, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(command))
            throw new ArgumentException("命令不能为空。", parameterName);
    }

    private string NormalizeCommand(string command) =>
        $"{command.TrimEnd('\r', '\n')}{CommandTerminator}";
}
