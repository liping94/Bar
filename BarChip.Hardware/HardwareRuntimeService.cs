using System.Diagnostics;
using BarChip.Hardware.Abstractions;
using BarChip.Hardware.Core.Interfaces;
using BarChip.Switches.Interfaces;
using Instrument.Interfaces;
using Spectrometer.Interfaces;
using TcpCommunication;

namespace BarChip.Hardware;

/// <summary>
/// 设备使用状态变更通知。
/// </summary>
/// <param name="DeviceId">设备配置标识。</param>
public sealed record HardwareUsageChanged(Guid DeviceId);
/// <summary>
/// 统一仪器和运动控制器对宿主公开的连接状态。
/// </summary>
public enum HardwareConnectionState { Disconnected, Connecting, Connected, Reconnecting, Failed, Disposed }
/// <summary>设备通信状态变更通知，连接代次用于过滤旧会话的迟到回调。</summary>
/// <param name="DeviceId">设备配置标识。</param>
/// <param name="State">运行状态。</param>
/// <param name="Error">错误信息。</param>
/// <param name="SessionId">本次连接的唯一标识。</param>
public sealed record HardwareConnectionChanged(Guid DeviceId, HardwareConnectionState State, Exception? Error, Guid SessionId);

/// <summary>
/// 每条连接只有一个所有者；每个 Action 在整个操作期间独占其申请的设备。
/// </summary>
public sealed class HardwareRuntimeService : IDisposable
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, Entry> _connections = new();
    private readonly HashSet<object> _requests = new(ReferenceEqualityComparer.Instance);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly IHardwareDriverFactory _drivers;
    private bool _disposed;

    /// <summary>
    /// 初始化 HardwareRuntimeService 实例。
    /// </summary>
    /// <param name="drivers">硬件驱动工厂。</param>
    public HardwareRuntimeService(IHardwareDriverFactory drivers) => _drivers = drivers;
    public event EventHandler<HardwareUsageChanged>? UsageChanged;
    public event EventHandler<HardwareConnectionChanged>? ConnectionChanged;
    /// <summary>
    /// 获取设备的实际连接状态。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>设备连接状态；设备不存在时为 null。</returns>
    public HardwareConnectionState? GetConnectionState(Guid id)
    {
        lock (_sync) return _connections.TryGetValue(id, out var entry)
            ? entry.Motion is { } motion ? MapMotionState(motion.State) : entry.Connection?.State switch
            {
                CommunicationState.Open => HardwareConnectionState.Connected,
                CommunicationState.Faulted => HardwareConnectionState.Failed,
                CommunicationState.Disposed => HardwareConnectionState.Disposed,
                _ => HardwareConnectionState.Disconnected
            } : null;
    }

    public bool IsCurrentConnection(Guid id, Guid sessionId)
    { lock (_sync) return _connections.TryGetValue(id, out var entry) && !entry.Retired && entry.SessionId == sessionId; }

    private static HardwareConnectionState MapMotionState(TcpConnectionState state) => state switch
    {
        TcpConnectionState.Connected => HardwareConnectionState.Connected,
        TcpConnectionState.Connecting => HardwareConnectionState.Connecting,
        TcpConnectionState.Reconnecting => HardwareConnectionState.Reconnecting,
        TcpConnectionState.Failed => HardwareConnectionState.Failed,
        TcpConnectionState.Disposed => HardwareConnectionState.Disposed,
        _ => HardwareConnectionState.Disconnected
    };

    private void NotifyConnection(Entry entry, HardwareConnectionState state, Exception? error)
    {
        lock (_sync)
            if (entry.Retired || !_connections.TryGetValue(entry.Device.Id, out var current) || !ReferenceEquals(current, entry)) return;
        if (ConnectionChanged is not { } handlers) return;
        foreach (EventHandler<HardwareConnectionChanged> handler in handlers.GetInvocationList())
        {
            try { handler(this, new(entry.Device.Id, state, error, entry.SessionId)); }
            catch (Exception failure) { Trace.TraceError($"通知设备连接状态失败：{failure}"); }
        }
    }
    /// <summary>
    /// 判断指定设备是否已被流程占用。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>指定设备是否已被流程占用的判断结果。</returns>
    public bool IsInUse(Guid id) { lock (_sync) return _connections.TryGetValue(id, out var entry) && entry.Active; }
    /// <summary>
    /// 判断设备配置是否有可用的驱动工厂。
    /// </summary>
    /// <param name="device">设备配置。</param>
    /// <returns>设备配置是否有可用的驱动工厂的判断结果。</returns>
    public bool SupportsDriver(HardwareDevice device) => device.Kind == StationDeviceKinds.MotionController || _drivers.Supports(device.Kind, device.Model);

    /// <summary>
    /// 接管已连接的运控客户端，不创建第二条 TCP 连接。
    /// </summary>
    /// <param name="device">设备配置。</param>
    /// <param name="client">通信客户端。</param>
    public void AttachMotion(HardwareDevice device, ITcpCommunicationClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (device.Id == Guid.Empty || device.Kind != StationDeviceKinds.MotionController)
            throw new ArgumentException("设备 ID 或类型无效。", nameof(device));
        lock (_sync)
        {
            ThrowIfDisposed();
            if (!client.IsConnected) throw new InvalidOperationException("不能注册尚未连接的运控会话。");
            if (_connections.ContainsKey(device.Id)) throw new InvalidOperationException($"设备“{device.Name}”已有连接。");
            var entry = new Entry(device, client);
            _connections.Add(device.Id, entry);
            entry.StateHandler = (_, args) => NotifyConnection(entry, MapMotionState(args.State), args.Error);
            client.ConnectionStateChanged += entry.StateHandler;
        }
    }

    /// <summary>
    /// 成功后接管已经打开的连接。失败时连接仍归调用者所有。
    /// </summary>
    /// <param name="device">设备配置。</param>
    /// <param name="connection">通信连接。</param>
    /// <param name="connectionMode">已经打开的会话使用的接口。</param>
    public void Attach(HardwareDevice device, ICommunication connection, InstrumentConnectionMode connectionMode)
        => Attach([(device, connection, connectionMode)]);

    /// <summary>一次发布机箱的全部模块会话。任一检查失败时，所有连接仍由调用者持有。</summary>
    public void Attach(IReadOnlyCollection<(HardwareDevice Device, ICommunication Connection, InstrumentConnectionMode Mode)> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        var pending = sessions.ToArray();
        if (pending.Length == 0 || pending.Select(s => s.Device.Id).Distinct().Count() != pending.Length
            || pending.Select(s => s.Connection).Distinct(ReferenceEqualityComparer.Instance).Count() != pending.Length)
            throw new ArgumentException("设备连接为空或重复。", nameof(sessions));
        lock (_sync)
        {
            ThrowIfDisposed();
            foreach (var (device, connection, mode) in pending)
            {
                ArgumentNullException.ThrowIfNull(connection);
                if (device.Id == Guid.Empty || !StationDeviceKeys.IsDeviceKind(device.Kind) || device.Kind == StationDeviceKinds.MotionController)
                    throw new ArgumentException("设备 ID 或类型无效。", nameof(sessions));
                if (!Enum.IsDefined(typeof(InstrumentConnectionMode), mode))
                    throw new ArgumentOutOfRangeException(nameof(sessions));
                if (!connection.IsConnected) throw new InvalidOperationException("不能注册尚未连接的通信会话。");
                if (_connections.ContainsKey(device.Id)) throw new InvalidOperationException($"设备“{device.Name}”已有连接。");
            }
            var entries = pending.Select(s => new Entry(s.Device, s.Connection, s.Mode)).ToArray();
            try
            {
                foreach (var entry in entries)
                {
                    entry.CommunicationHandler = (_, args) => NotifyConnection(entry, args.State switch
                    {
                        CommunicationState.Open => HardwareConnectionState.Connected,
                        CommunicationState.Faulted => HardwareConnectionState.Failed,
                        CommunicationState.Disposed => HardwareConnectionState.Disposed,
                        _ => HardwareConnectionState.Disconnected
                    }, args.Error);
                    entry.Connection!.StateChanged += entry.CommunicationHandler;
                    _connections.Add(entry.Device.Id, entry);
                }
            }
            catch
            {
                foreach (var entry in entries.Where(e => e.CommunicationHandler is not null))
                {
                    _connections.Remove(entry.Device.Id);
                    entry.Connection!.StateChanged -= entry.CommunicationHandler;
                }
                throw;
            }
        }
    }

    /// <summary>
    /// 在调用线程原子地拒绝占用中的设备，再异步释放空闲连接。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public Task DisconnectAsync(Guid id) => DisconnectAsync([id]);

    /// <summary>任一模块正在使用时，保留机箱内的全部会话。</summary>
    public Task DisconnectAsync(IReadOnlyCollection<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        Entry[] entries;
        lock (_sync)
        {
            entries = ids.Distinct().Select(id => _connections.GetValueOrDefault(id)).OfType<Entry>().ToArray();
            if (entries.FirstOrDefault(e => e.Active) is { } active)
                throw new InvalidOperationException($"设备“{active.Device.Name}”正在被流程使用，请等待操作完成。");
            foreach (var entry in entries)
            {
                _connections.Remove(entry.Device.Id);
                entry.Retired = true;
            }
        }
        foreach (var entry in entries) Notify(entry.Device.Id);
        return Task.WhenAll(entries.Select(entry => Task.Run(entry.Dispose)));
    }

    /// <summary>
    /// 调用者先按工位快照解析设备；owner 使用本次 IProcessContext，禁止其嵌套或并发申请。
    /// </summary>
    /// <param name="owner">所属对象。</param>
    /// <param name="devices">设备集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回需在使用结束后释放的设备独占租约。</returns>
    public Task<IStationDevicesLease> AcquireAsync(object owner, IReadOnlyCollection<HardwareDevice> devices,
        CancellationToken cancellationToken = default)
        => AcquireCoreAsync(owner, devices, new Dictionary<string, Guid>(StringComparer.Ordinal), cancellationToken);

    /// <summary>
    /// Key 已由工位快照解析；所有锁仍以实际设备 ID 为粒度。
    /// </summary>
    /// <param name="owner">所属对象。</param>
    /// <param name="devices">设备集合。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回需在使用结束后释放的设备独占租约。</returns>
    public Task<IStationDevicesLease> AcquireAsync(object owner, IReadOnlyDictionary<string, HardwareDevice> devices,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var keys = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var pair in devices)
        {
            if (pair.Value is null) throw new ArgumentException($"Key“{pair.Key}”的设备为空。", nameof(devices));
            if (!keys.TryAdd(StationDeviceKeys.Normalize(pair.Key), pair.Value.Id))
                throw new ArgumentException($"重复设备 Key：{pair.Key}。", nameof(devices));
        }
        return AcquireCoreAsync(owner, devices.Values.ToArray(), keys, cancellationToken);
    }

    /// <summary>
    /// 校验设备状态并取得设备使用锁。
    /// </summary>
    /// <param name="owner">所属对象。</param>
    /// <param name="devices">设备集合。</param>
    /// <param name="keys">稳定键集合或映射。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回需在使用结束后释放的设备独占租约。</returns>
    private async Task<IStationDevicesLease> AcquireCoreAsync(object owner, IReadOnlyCollection<HardwareDevice> devices,
        IReadOnlyDictionary<string, Guid> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(devices);
        if (devices.Count == 0 || devices.Any(d => d is null || d.Id == Guid.Empty || !StationDeviceKeys.IsDeviceKind(d.Kind))
            || devices.Select(d => d.Id).Distinct().Count() != devices.Count)
            throw new ArgumentException("一次申请须包含有效设备；同一实际设备不能重复申请。", nameof(devices));
        cancellationToken.ThrowIfCancellationRequested();
        Entry[] entries;
        lock (_sync)
        {
            ThrowIfDisposed();
            if (!_requests.Add(owner))
                throw new InvalidOperationException("同一 Action 上下文不能嵌套或并发申请设备，请一次申请全部所需设备。");
            try
            {
                entries = devices.OrderBy(d => d.Id).Select(device =>
                {
                    if (!_connections.TryGetValue(device.Id, out var entry) || !entry.IsConnected)
                        throw new InvalidOperationException($"设备“{device.Name}”（{device.Id}）尚未连接。");
                    if (entry.Device.Kind != device.Kind || entry.Device.Model != device.Model)
                        throw new InvalidOperationException($"设备“{device.Name}”的连接配置与当前目录不一致，请重新连接。");
                    if (!SupportsDriver(device))
                        throw new NotSupportedException($"设备“{device.Name}”型号“{device.Model}”尚未注册测量驱动。");
                    return entry;
                }).ToArray();
            }
            catch { _requests.Remove(owner); throw; }
        }

        var acquired = new List<Entry>();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdown.Token);
        try
        {
            foreach (var entry in entries)
            {
                await entry.Gate.WaitAsync(linked.Token).ConfigureAwait(false);
                try
                {
                    lock (_sync)
                    {
                        ThrowIfDisposed();
                        if (entry.Retired || !_connections.TryGetValue(entry.Device.Id, out var current)
                            || !ReferenceEquals(current, entry) || !entry.IsConnected)
                            throw new InvalidOperationException($"等待期间设备“{entry.Device.Name}”的连接已改变，请重新执行流程。");
                        entry.Active = true;
                    }
                }
                catch { entry.Gate.Release(); throw; }
                acquired.Add(entry);
                Notify(entry.Device.Id);
                if (entry.Motion is null && entry.Driver is null)
                {
                    var contract = HardwareModelCatalog.DriverContract(entry.Device.Kind)
                        ?? throw new NotSupportedException($"设备类别 {entry.Device.Kind} 没有注册驱动契约。");
                    var driver = await _drivers.CreateAsync(new HardwareDriverContext(entry.Device, entry.Borrowed!, entry.ConnectionMode), linked.Token)
                        .ConfigureAwait(false);
                    if (!contract.IsInstanceOfType(driver))
                    {
                        DisposeDriver(driver);
                        throw new InvalidOperationException($"设备“{entry.Device.Name}”的工厂返回了错误的驱动类型。");
                    }
                    entry.Driver = driver;
                }
            }
            linked.Token.ThrowIfCancellationRequested();
            return new Lease(this, owner, acquired.ToArray(), keys);
        }
        catch
        {
            Release(owner, acquired);
            throw;
        }
    }

    /// <summary>
    /// 释放当前持有的资源或设备使用权。
    /// </summary>
    /// <param name="owner">所属对象。</param>
    /// <param name="entries">条目集合。</param>
    private void Release(object owner, IReadOnlyList<Entry> entries)
    {
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries[i];
            bool dispose;
            lock (_sync)
            {
                entry.Active = false;
                dispose = entry.Retired;
                if (dispose && _connections.TryGetValue(entry.Device.Id, out var current) && ReferenceEquals(current, entry))
                    _connections.Remove(entry.Device.Id);
            }
            // 清理失败也必须释放其它设备和 owner，避免后续流程永久等待。
            try { if (dispose) entry.Dispose(); }
            catch (Exception ex) { Trace.TraceError($"释放设备失败：{ex}"); }
            finally { entry.Gate.Release(); Notify(entry.Device.Id); }
        }
        lock (_sync) _requests.Remove(owner);
    }

    /// <summary>
    /// 通知绑定目标刷新当前状态。
    /// </summary>
    /// <param name="id">稳定标识。</param>
    private void Notify(Guid id)
    {
        if (UsageChanged is not { } handlers) return;
        foreach (EventHandler<HardwareUsageChanged> handler in handlers.GetInvocationList())
        {
            try { handler(this, new HardwareUsageChanged(id)); }
            catch (Exception ex) { Trace.TraceError($"通知设备状态失败：{ex}"); }
        }
    }

    /// <summary>
    /// 检查实例是否已释放。
    /// </summary>
    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(HardwareRuntimeService));
    }

    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose()
    {
        Entry[] idle;
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var entry in _connections.Values) entry.Retired = true;
            idle = _connections.Values.Where(entry => !entry.Active).ToArray();
            foreach (var entry in idle) _connections.Remove(entry.Device.Id);
        }
        _shutdown.Cancel();
        foreach (var entry in idle)
        {
            try { entry.Dispose(); }
            catch (Exception ex) { Trace.TraceError($"关闭设备失败：{ex}"); }
        }
        // 活动 lease 在释放时关闭自己的连接；不提前 Dispose 等待者正在使用的信号量/令牌源。
    }

    /// <summary>
    /// 释放设备驱动实例。
    /// </summary>
    /// <param name="driver">设备驱动实例。</param>
    private static void DisposeDriver(object? driver)
    {
        if (driver is IDisposable disposable) disposable.Dispose();
    }

    private sealed class Entry
    {
        public Guid SessionId { get; } = Guid.NewGuid();
        public EventHandler<CommunicationStateChanged>? CommunicationHandler { get; set; }
        /// <summary>
        /// 初始化 Entry 实例。
        /// </summary>
        /// <param name="device">设备配置。</param>
        /// <param name="connection">通信连接。</param>
        public Entry(HardwareDevice device, ICommunication connection, InstrumentConnectionMode connectionMode)
        {
            Device = device; Connection = connection; Borrowed = new BorrowedCommunication(connection);
            ConnectionMode = connectionMode;
        }
        /// <summary>
        /// 初始化 Entry 实例。
        /// </summary>
        /// <param name="device">设备配置。</param>
        /// <param name="motion">运动控制客户端。</param>
        public Entry(HardwareDevice device, ITcpCommunicationClient motion)
        { Device = device; Motion = motion; }
        /// <summary>
        /// 设备配置。
        /// </summary>
        public HardwareDevice Device { get; }
        /// <summary>
        /// 通信连接。
        /// </summary>
        public ICommunication? Connection { get; }
        /// <summary>仪器连接的接口，随会话固定。</summary>
        public InstrumentConnectionMode ConnectionMode { get; }
        /// <summary>
        /// 借用的通信接口。
        /// </summary>
        public BorrowedCommunication? Borrowed { get; }
        /// <summary>
        /// 运动控制客户端。
        /// </summary>
        public ITcpCommunicationClient? Motion { get; }
        /// <summary>
        /// 连接状态变更处理函数。
        /// </summary>
        public EventHandler<TcpConnectionStateChangedEventArgs>? StateHandler { get; set; }
        /// <summary>
        /// 设备是否已连接。
        /// </summary>
        public bool IsConnected => Motion?.IsConnected ?? Connection?.IsConnected == true;
        /// <summary>
        /// 用于互斥访问的同步锁。
        /// </summary>
        public SemaphoreSlim Gate { get; } = new(1, 1);
        /// <summary>
        /// 设备驱动实例。
        /// </summary>
        public object? Driver { get; set; }
        /// <summary>
        /// 当前活动状态。
        /// </summary>
        public bool Active { get; set; }
        /// <summary>
        /// 是否已退出使用。
        /// </summary>
        public bool Retired { get; set; }
        private int _disposed;
        /// <summary>
        /// 释放当前实例使用的资源。
        /// </summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            try { DisposeDriver(Driver); }
            finally
            {
                Borrowed?.Retire();
                if (Motion is not null)
                {
                    Motion.ConnectionStateChanged -= StateHandler;
                    Motion.Dispose();
                }
                if (Connection is not null)
                {
                    Connection.StateChanged -= CommunicationHandler;
                    Connection.Dispose();
                }
            }
        }
    }

    private sealed class Lease : IStationDevicesLease
    {
        private readonly HardwareRuntimeService _service;
        private readonly object _owner;
        private Entry[]? _entries;
        private readonly IReadOnlyDictionary<string, Guid> _keys;
        private readonly Dictionary<Guid, BorrowedMotionClient> _motion = new();
        /// <summary>
        /// 初始化 Lease 实例。
        /// </summary>
        /// <param name="service">硬件运行时服务。</param>
        /// <param name="owner">所属对象。</param>
        /// <param name="entries">条目集合。</param>
        /// <param name="keys">稳定键集合或映射。</param>
        public Lease(HardwareRuntimeService service, object owner, Entry[] entries, IReadOnlyDictionary<string, Guid> keys)
        { _service = service; _owner = owner; _entries = entries; _keys = keys; }
        /// <summary>
        /// 源表接口。
        /// </summary>
        public ISourceMeter SourceMeter => Get<ISourceMeter>(StationDeviceKinds.SourceMeter);
        /// <summary>
        /// 光谱仪接口。
        /// </summary>
        public ISpectrometer Spectrometer => Get<ISpectrometer>(StationDeviceKinds.Spectrometer);
        /// <summary>
        /// 获取源表接口。
        /// </summary>
        /// <param name="key">用于查找或绑定的键。</param>
        /// <returns>已申请设备对应的源表接口。</returns>
        public ISourceMeter GetSourceMeter(string key) => (ISourceMeter)GetEntry(key, StationDeviceKinds.SourceMeter).Driver!;
        /// <summary>
        /// 获取光谱仪接口。
        /// </summary>
        /// <param name="key">用于查找或绑定的键。</param>
        /// <returns>已申请设备对应的光谱仪接口。</returns>
        public ISpectrometer GetSpectrometer(string key) => (ISpectrometer)GetEntry(key, StationDeviceKinds.Spectrometer).Driver!;
        /// <summary>
        /// 获取运动控制器接口。
        /// </summary>
        /// <param name="key">用于查找或绑定的键。</param>
        /// <returns>运动控制通信客户端。</returns>
        public ITcpCommunicationClient GetMotionController(string key) => Motion(GetEntry(key, StationDeviceKinds.MotionController));

        public IOpticalSwitch GetOpticalSwitch(string key) => (IOpticalSwitch)GetEntry(key, StationDeviceKinds.OpticalSwitch).Driver!;

        public IElectricalSwitch GetElectricalSwitch(string key) => (IElectricalSwitch)GetEntry(key, StationDeviceKinds.ElectricalSwitch).Driver!;

        /// <summary>按工位绑定 Key 获取本次租用的数字万用表。</summary>
        public IDigitalMultimeter GetDigitalMultimeter(string key) =>
            (IDigitalMultimeter)GetEntry(key, StationDeviceKinds.DigitalMultimeter).Driver!;
        /// <summary>
        /// 运动控制器接口。
        /// </summary>
        public ITcpCommunicationClient MotionController => Motion(GetSingle(StationDeviceKinds.MotionController));
        /// <summary>
        /// 取得已申请的运动控制客户端。
        /// </summary>
        /// <param name="entry">当前条目。</param>
        /// <returns>运动控制通信客户端。</returns>
        private ITcpCommunicationClient Motion(Entry entry)
        {
            if (!_motion.TryGetValue(entry.Device.Id, out var client))
                _motion.Add(entry.Device.Id, client = new BorrowedMotionClient(entry.Motion!));
            return client;
        }

        /// <summary>
        /// 查找设备运行条目。
        /// </summary>
        /// <param name="key">用于查找或绑定的键。</param>
        /// <param name="kind">种类。</param>
        /// <returns>匹配的设备运行条目。</returns>
        private Entry GetEntry(string key, StationDeviceKinds kind)
        {
            var entries = _entries ?? throw new ObjectDisposedException(nameof(IStationDevicesLease));
            key = StationDeviceKeys.Normalize(key);
            if (!_keys.TryGetValue(key, out var id)) throw new InvalidOperationException($"此次租用未申请设备 Key“{key}”。");
            var entry = entries.Single(e => e.Device.Id == id);
            if (entry.Device.Kind != kind) throw new InvalidOperationException($"Key“{key}”的设备不是 {kind}。");
            return entry;
        }

        /// <summary>
        /// 获取满足类型约束的单个设备实例。
        /// </summary>
        /// <param name="kind">种类。</param>
        /// <returns>匹配的设备运行条目。</returns>
        private Entry GetSingle(StationDeviceKinds kind)
        {
            var entries = _entries ?? throw new ObjectDisposedException(nameof(IStationDevicesLease));
            var matches = entries.Where(entry => entry.Device.Kind == kind).ToArray();
            if (matches.Length == 0) throw new InvalidOperationException($"此次使用权未申请 {kind}。");
            if (matches.Length > 1) throw new InvalidOperationException($"此次申请了多台 {kind}，请按设备 Key 获取。");
            return matches[0];
        }

        /// <summary>
        /// 获取指定键对应的值。
        /// </summary>
        /// <param name="kind">种类。</param>
        /// <returns>转换或读取到的指定类型对象。</returns>
        private T Get<T>(StationDeviceKinds kind)
        {
            return (T)GetSingle(kind).Driver!;
        }
        /// <summary>
        /// 释放当前实例使用的资源。
        /// </summary>
        public void Dispose()
        {
            var entries = Interlocked.Exchange(ref _entries, null);
            if (entries is not null)
            {
                foreach (var motion in _motion.Values) motion.Dispose();
                _service.Release(_owner, entries);
            }
        }
    }
}
