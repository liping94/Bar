using System.Diagnostics;
using BarChip.Hardware.Abstractions;
using Instrument.Interfaces;
using Spectrometer.Interfaces;
using TcpCommunication;

namespace BarChip.Hardware;

public sealed record HardwareUsageChanged(Guid DeviceId);
public sealed record HardwareConnectionChanged(Guid DeviceId, TcpConnectionState State, Exception? Error);

/// <summary>每条连接只有一个所有者；每个 Action 在整个操作期间独占其申请的设备。</summary>
public sealed class HardwareRuntimeService : IDisposable
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, Entry> _connections = new();
    private readonly HashSet<object> _requests = new(ReferenceEqualityComparer.Instance);
    private readonly CancellationTokenSource _shutdown = new();
    private readonly IHardwareDriverFactory _drivers;
    private bool _disposed;

    public HardwareRuntimeService(IHardwareDriverFactory drivers) => _drivers = drivers;
    public event EventHandler<HardwareUsageChanged>? UsageChanged;
    public event EventHandler<HardwareConnectionChanged>? ConnectionChanged;
    public TcpConnectionState? GetMotionState(Guid id)
    { lock (_sync) return _connections.TryGetValue(id, out var entry) ? entry.Motion?.State : null; }
    public bool IsInUse(Guid id) { lock (_sync) return _connections.TryGetValue(id, out var entry) && entry.Active; }
    public bool SupportsDriver(HardwareDevice device) => device.Kind == StationDeviceKinds.MotionController || _drivers.Supports(device.Kind, device.Model);

    /// <summary>接管已连接的运控客户端，不创建第二条 TCP 连接。</summary>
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
            entry.StateHandler = (_, args) =>
            {
                lock (_sync)
                    if (entry.Retired || !_connections.TryGetValue(device.Id, out var current) || !ReferenceEquals(current, entry)) return;
                if (ConnectionChanged is not { } handlers) return;
                foreach (EventHandler<HardwareConnectionChanged> handler in handlers.GetInvocationList())
                {
                    try { handler(this, new(device.Id, args.State, args.Error)); }
                    catch (Exception ex) { Trace.TraceError($"通知运控连接状态失败：{ex}"); }
                }
            };
            client.ConnectionStateChanged += entry.StateHandler;
        }
    }

    /// <summary>成功后接管已经打开的连接。失败时连接仍归调用者所有。</summary>
    public void Attach(HardwareDevice device, ICommunication connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (device.Id == Guid.Empty || device.Kind is not (StationDeviceKinds.SourceMeter or StationDeviceKinds.Spectrometer))
            throw new ArgumentException("设备 ID 或类型无效。", nameof(device));
        lock (_sync)
        {
            ThrowIfDisposed();
            if (!connection.IsConnected) throw new InvalidOperationException("不能注册尚未连接的通信会话。");
            if (!_connections.TryAdd(device.Id, new Entry(device, connection)))
                throw new InvalidOperationException($"设备“{device.Name}”已有连接。");
        }
    }

    /// <summary>在调用线程原子地拒绝占用中的设备，再异步释放空闲连接。</summary>
    public Task DisconnectAsync(Guid id)
    {
        Entry? entry;
        lock (_sync)
        {
            if (!_connections.TryGetValue(id, out entry)) return Task.CompletedTask;
            if (entry.Active) throw new InvalidOperationException($"设备“{entry.Device.Name}”正在被流程使用，请等待操作完成。");
            _connections.Remove(id);
            entry.Retired = true;
        }
        Notify(id);
        return Task.Run(entry.Dispose);
    }

    /// <summary>调用者先按工位快照解析设备；owner 使用本次 IProcessContext，禁止其嵌套或并发申请。</summary>
    public Task<IStationDevicesLease> AcquireAsync(object owner, IReadOnlyCollection<HardwareDevice> devices,
        CancellationToken cancellationToken = default)
        => AcquireCoreAsync(owner, devices, new Dictionary<string, Guid>(StringComparer.Ordinal), cancellationToken);

    /// <summary>Key 已由工位快照解析；所有锁仍以实际设备 ID 为粒度。</summary>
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
                    var driver = await _drivers.CreateAsync(new HardwareDriverContext(entry.Device, entry.Borrowed!), linked.Token)
                        .ConfigureAwait(false);
                    if (entry.Device.Kind == StationDeviceKinds.SourceMeter ? driver is not ISourceMeter : driver is not ISpectrometer)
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

    private void Notify(Guid id)
    {
        if (UsageChanged is not { } handlers) return;
        foreach (EventHandler<HardwareUsageChanged> handler in handlers.GetInvocationList())
        {
            try { handler(this, new HardwareUsageChanged(id)); }
            catch (Exception ex) { Trace.TraceError($"通知设备状态失败：{ex}"); }
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(HardwareRuntimeService));
    }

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

    private static void DisposeDriver(object? driver)
    {
        if (driver is IDisposable disposable) disposable.Dispose();
        else if (driver is ISpectrometer spectrometer) spectrometer.Disconnect();
    }

    private sealed class Entry
    {
        public Entry(HardwareDevice device, ICommunication connection)
        {
            Device = device; Connection = connection; Borrowed = new BorrowedCommunication(connection);
        }
        public Entry(HardwareDevice device, ITcpCommunicationClient motion)
        { Device = device; Motion = motion; }
        public HardwareDevice Device { get; }
        public ICommunication? Connection { get; }
        public BorrowedCommunication? Borrowed { get; }
        public ITcpCommunicationClient? Motion { get; }
        public EventHandler<TcpConnectionStateChangedEventArgs>? StateHandler { get; set; }
        public bool IsConnected => Motion?.IsConnected ?? Connection?.IsConnected == true;
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public object? Driver { get; set; }
        public bool Active { get; set; }
        public bool Retired { get; set; }
        private int _disposed;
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
                Connection?.Dispose();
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
        public Lease(HardwareRuntimeService service, object owner, Entry[] entries, IReadOnlyDictionary<string, Guid> keys)
        { _service = service; _owner = owner; _entries = entries; _keys = keys; }
        public ISourceMeter SourceMeter => Get<ISourceMeter>(StationDeviceKinds.SourceMeter);
        public ISpectrometer Spectrometer => Get<ISpectrometer>(StationDeviceKinds.Spectrometer);
        public ISourceMeter GetSourceMeter(string key) => (ISourceMeter)GetEntry(key, StationDeviceKinds.SourceMeter).Driver!;
        public ISpectrometer GetSpectrometer(string key) => (ISpectrometer)GetEntry(key, StationDeviceKinds.Spectrometer).Driver!;
        public ITcpCommunicationClient GetMotionController(string key) => Motion(GetEntry(key, StationDeviceKinds.MotionController));
        public ITcpCommunicationClient MotionController => Motion(GetSingle(StationDeviceKinds.MotionController));
        public ITcpCommunicationClient Monitor => MotionController;

        private ITcpCommunicationClient Motion(Entry entry)
        {
            if (!_motion.TryGetValue(entry.Device.Id, out var client))
                _motion.Add(entry.Device.Id, client = new BorrowedMotionClient(entry.Motion!));
            return client;
        }

        private Entry GetEntry(string key, StationDeviceKinds kind)
        {
            var entries = _entries ?? throw new ObjectDisposedException(nameof(IStationDevicesLease));
            key = StationDeviceKeys.Normalize(key);
            if (!_keys.TryGetValue(key, out var id)) throw new InvalidOperationException($"此次租用未申请设备 Key“{key}”。");
            var entry = entries.Single(e => e.Device.Id == id);
            if (entry.Device.Kind != kind) throw new InvalidOperationException($"Key“{key}”的设备不是 {kind}。");
            return entry;
        }

        private Entry GetSingle(StationDeviceKinds kind)
        {
            var entries = _entries ?? throw new ObjectDisposedException(nameof(IStationDevicesLease));
            var matches = entries.Where(entry => entry.Device.Kind == kind).ToArray();
            if (matches.Length == 0) throw new InvalidOperationException($"此次使用权未申请 {kind}。");
            if (matches.Length > 1) throw new InvalidOperationException($"此次申请了多台 {kind}，请按设备 Key 获取。");
            return matches[0];
        }

        private T Get<T>(StationDeviceKinds kind)
        {
            return (T)GetSingle(kind).Driver!;
        }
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
