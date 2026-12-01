using BarChip.Flow.Actions;
using BarChip.Flow.Configuration;
using FlowEngine;

namespace BarChip.Flow.Runtime;

/// <summary>工位 ID 为作用域，同名信号在不同工位中互不影响。</summary>
public readonly record struct FlowSignalAddress(Guid StationId, string Name)
{
    public override string ToString() => $"{StationId:N}/{Name}";

    public static FlowSignalAddress Parse(string value)
    {
        if (TryParse(value, out var address)) return address;
        throw new InvalidOperationException("请选择有效的目标工位信号。");
    }

    public static bool TryParse(string? value, out FlowSignalAddress address)
    {
        var separator = value?.IndexOf('/') ?? -1;
        if (separator > 0 && Guid.TryParse(value![..separator], out var stationId)
            && stationId != Guid.Empty && !string.IsNullOrWhiteSpace(value[(separator + 1)..]))
        {
            address = new(stationId, value[(separator + 1)..].Trim());
            return true;
        }
        address = default;
        return false;
    }
}

public sealed record FlowStationConfiguration(Guid Id, string Name, FlowConfiguration Configuration);
public sealed record FlowSignalDeclaration(FlowSignalAddress Address, Guid NodeId, bool InitialPermit);

/// <summary>纯运行时服务；许可和等待任务不序列化到型号配置。</summary>
public interface IFlowSignalSession : IDisposable
{
    Task WaitAsync(FlowRunScope scope, FlowSignalAddress address, int timeoutMilliseconds, CancellationToken cancellationToken);
    void Publish(FlowRunScope scope, FlowSignalAddress address);
    string DisplayName(FlowSignalAddress address);
    void Invalidate(Guid stationId, string reason);
    void Reset(Guid stationId);
}

/// <summary>每个 Runner 的会话身份；重置后旧节点持有的身份不能继续发布。</summary>
public sealed class FlowRunScope(IFlowSignalSession session, Guid stationId, Guid epoch)
{
    public IFlowSignalSession Session { get; } = session;
    public Guid StationId { get; } = stationId;
    public Guid Epoch { get; } = epoch;
    public Guid InvocationId { get; } = Guid.NewGuid();
    // 去重数据跟随单次节点调用释放，不随生产会话持续累积。
    internal HashSet<FlowSignalAddress> Publications { get; } = new();
    internal FlowRunScope ForNode() => new(Session, StationId, Epoch);

    public static FlowRunScope From(IProcessContext context) => context is FlowNodeExecutionContext { Scope: { } scope }
        ? scope : throw new InvalidOperationException("当前流程没有信号运行会话，请从生产入口或流程试运行启动。");
}

/// <summary>按信号连通关系管理协作组。锁内只修改状态，任务使用异步延续避免重入。</summary>
public sealed class FlowSignalSession : IFlowSignalSession
{
    private sealed class Group
    {
        public HashSet<Guid> Stations { get; } = new();
        public Guid Epoch = Guid.NewGuid();
        public string? Error;
    }

    private sealed class Waiter
    {
        public TaskCompletionSource<bool> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public LinkedListNode<Waiter>? Node;
    }

    private sealed class Channel(FlowSignalDeclaration declaration, Group group)
    {
        public FlowSignalDeclaration Declaration { get; } = declaration;
        public Group Group { get; } = group;
        public bool Permit = declaration.InitialPermit;
        public LinkedList<Waiter> Waiters { get; } = new();
    }

    private readonly object _sync = new();
    private readonly Dictionary<Guid, Group> _groups = new();
    private readonly Dictionary<FlowSignalAddress, Channel> _channels = new();
    private readonly Dictionary<Guid, string> _names;
    private readonly FlowStationConfiguration[] _definitions;
    private bool _disposed;

    public event Action<IReadOnlyCollection<Guid>, string>? Invalidated;
    public IReadOnlyList<FlowSignalDeclaration> Signals => _channels.Values.Select(c => c.Declaration).ToArray();

    public FlowSignalSession(IEnumerable<FlowStationConfiguration> stations)
    {
        var definitions = stations.Select(s => s with { Configuration = s.Configuration.Clone() }).ToArray();
        _definitions = definitions;
        _names = definitions.ToDictionary(s => s.Id, s => s.Name);
        var links = definitions.ToDictionary(s => s.Id, _ => new HashSet<Guid>());
        var declarations = new Dictionary<FlowSignalAddress, FlowSignalDeclaration>();
        foreach (var station in definitions)
        foreach (var node in station.Configuration.Nodes.Where(n => n.IsEnabled() && n.GetActionId() == WaitSignalAction.Id))
        {
            var name = node.Parameters.GetValueOrDefault(nameof(WaitSignalAction.SignalName))?.Trim();
            if (string.IsNullOrEmpty(name)) throw new InvalidOperationException($"{station.Name} 的等待节点缺少信号名称。");
            var address = new FlowSignalAddress(station.Id, name);
            var initial = bool.TryParse(node.Parameters.GetValueOrDefault(nameof(WaitSignalAction.InitialPermit)), out var allowed) && allowed;
            if (!declarations.TryAdd(address, new(address, node.Id, initial)))
                throw new InvalidOperationException($"{station.Name} 重复声明信号“{name}”。");
        }

        foreach (var station in definitions)
        foreach (var node in station.Configuration.Nodes.Where(n => n.IsEnabled() && n.GetActionId() == PublishSignalAction.Id))
        {
            var target = FlowSignalAddress.Parse(node.Parameters.GetValueOrDefault(nameof(PublishSignalAction.Target)) ?? "");
            if (!declarations.ContainsKey(target))
                throw new InvalidOperationException($"{station.Name} 的发送节点引用了不存在的等待信号。");
            links[station.Id].Add(target.StationId);
            links[target.StationId].Add(station.Id);
        }

        foreach (var station in definitions)
        {
            if (_groups.ContainsKey(station.Id)) continue;
            var group = new Group();
            var pending = new Stack<Guid>(); pending.Push(station.Id);
            while (pending.Count > 0)
            {
                var id = pending.Pop();
                if (!group.Stations.Add(id)) continue;
                _groups[id] = group;
                foreach (var adjacent in links[id]) pending.Push(adjacent);
            }
        }
        foreach (var declaration in declarations.Values)
            _channels.Add(declaration.Address, new(declaration, _groups[declaration.Address.StationId]));
    }

    public FlowRunScope CreateScope(Guid stationId)
    {
        lock (_sync)
        {
            var group = GetGroup(stationId);
            EnsureValid(group);
            return new(this, stationId, group.Epoch);
        }
    }

    public bool IsInvalid(Guid stationId) { lock (_sync) return GetGroup(stationId).Error is not null; }
    public IReadOnlyCollection<Guid> RelatedStations(Guid stationId) { lock (_sync) return GetGroup(stationId).Stations.ToArray(); }
    public bool HasInvalidGroups { get { lock (_sync) return _groups.Values.Any(g => g.Error is not null); } }

    /// <summary>首根 Bar 到达某工位时，下游尚未收到物料；检查首根必经前缀上的无限等待。</summary>
    public void ValidateSequential(IReadOnlyList<Guid> stationOrder)
    {
        lock (_sync)
        {
            var possible = _channels.Where(p => p.Value.Permit).Select(p => p.Key).ToHashSet();
            foreach (var stationId in stationOrder)
            {
                var graph = _definitions.Single(s => s.Id == stationId).Configuration;
                var id = graph.Nodes.Single(n => n.Kind == FlowNodeKind.Start).Id;
                var seen = new HashSet<Guid>();
                while (seen.Add(id))
                {
                    var node = graph.Nodes.Single(n => n.Id == id);
                    if (node.IsEnabled() && node.GetActionId() == WaitSignalAction.Id)
                    {
                        var address = new FlowSignalAddress(stationId, node.Parameters[nameof(WaitSignalAction.SignalName)]!.Trim());
                        var hasTimeout = int.TryParse(node.Parameters.GetValueOrDefault(nameof(WaitSignalAction.TimeoutMilliseconds)), out var timeout) && timeout > 0;
                        if (!hasTimeout && !possible.Contains(address))
                            throw new InvalidOperationException($"依次测试的首根 Bar 无法获得信号“{DisplayName(address)}”。请检查初始许可和发送位置。");
                    }
                    if (node.IsEnabled() && node.GetActionId() == PublishSignalAction.Id)
                        possible.Add(FlowSignalAddress.Parse(node.Parameters[nameof(PublishSignalAction.Target)]!));
                    var edges = graph.Connections.Where(e => e.SourceId == id).ToArray();
                    // 脚本和分支的实际路线由运行结果决定，这里只检查必经的单路前缀。
                    if (node.Mode == FlowExecutionMode.Script || edges.Length != 1 || edges[0].SourceOutput != FlowOutput.Success) break;
                    id = edges[0].TargetId;
                }
                foreach (var publisher in graph.Nodes.Where(n => n.IsEnabled() && n.GetActionId() == PublishSignalAction.Id))
                    possible.Add(FlowSignalAddress.Parse(publisher.Parameters[nameof(PublishSignalAction.Target)]!));
            }
        }
    }

    public async Task WaitAsync(FlowRunScope scope, FlowSignalAddress address, int timeoutMilliseconds, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (timeoutMilliseconds < 0) throw new ArgumentOutOfRangeException(nameof(timeoutMilliseconds));
        Channel channel;
        var waiter = new Waiter();
        lock (_sync)
        {
            channel = GetChannel(scope, address);
            if (address.StationId != scope.StationId) throw new InvalidOperationException("等待节点只能领取本工位的信号。");
            if (channel.Permit) { channel.Permit = false; return; }
            waiter.Node = channel.Waiters.AddLast(waiter);
        }
        using var timeout = new CancellationTokenSource();
        if (timeoutMilliseconds > 0) timeout.CancelAfter(timeoutMilliseconds);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        using var registration = linked.Token.Register(() =>
        {
            lock (_sync)
            {
                if (waiter.Node?.List is null) return;
                channel.Waiters.Remove(waiter.Node);
                if (cancellationToken.IsCancellationRequested) waiter.Completion.TrySetCanceled(cancellationToken);
                else waiter.Completion.TrySetException(new TimeoutException($"等待信号“{DisplayName(address)}”超时。"));
            }
        });
        await waiter.Completion.Task.ConfigureAwait(false);
    }

    public void Publish(FlowRunScope scope, FlowSignalAddress address)
    {
        lock (_sync)
        {
            var channel = GetChannel(scope, address);
            if (scope.Publications.Contains(address)) return;
            if (channel.Permit) throw new InvalidOperationException($"信号“{DisplayName(address)}”已有未领取许可，不能重复累积。");
            scope.Publications.Add(address);
            if (channel.Waiters.First is { } first)
            {
                channel.Waiters.Remove(first);
                first.Value.Completion.TrySetResult(true);
            }
            else channel.Permit = true;
        }
    }

    public string DisplayName(FlowSignalAddress address) => $"{_names.GetValueOrDefault(address.StationId, address.StationId.ToString())} / {address.Name}";

    public void Invalidate(Guid stationId, string reason)
    {
        Guid[] affected;
        lock (_sync)
        {
            var group = GetGroup(stationId);
            if (group.Error is not null) return;
            group.Error = reason;
            affected = group.Stations.ToArray();
            foreach (var channel in _channels.Values.Where(c => ReferenceEquals(c.Group, group)))
            {
                channel.Permit = false;
                foreach (var waiter in channel.Waiters)
                    waiter.Completion.TrySetException(new InvalidOperationException($"协作已中断，相关工位停止后可重新开始：{reason}"));
                channel.Waiters.Clear();
            }
        }
        Invalidated?.Invoke(affected, reason);
    }

    public void Reset(Guid stationId)
    {
        lock (_sync)
        {
            var group = GetGroup(stationId);
            var channels = _channels.Values.Where(c => ReferenceEquals(c.Group, group)).ToArray();
            if (channels.Any(c => c.Waiters.Count > 0)) throw new InvalidOperationException("协作工位仍在等待，不能重置。");
            group.Epoch = Guid.NewGuid(); group.Error = null;
            foreach (var channel in channels)
            {
                channel.Permit = channel.Declaration.InitialPermit;
            }
        }
    }

    private Group GetGroup(Guid id) => !_disposed && _groups.TryGetValue(id, out var group)
        ? group : throw new InvalidOperationException("信号会话已结束或工位不存在。");

    private static void EnsureValid(Group group)
    {
        if (group.Error is not null) throw new InvalidOperationException($"协作已中断，相关工位停止后可重新开始：{group.Error}");
    }

    private Channel GetChannel(FlowRunScope scope, FlowSignalAddress address)
    {
        var group = GetGroup(scope.StationId); EnsureValid(group);
        if (!ReferenceEquals(scope.Session, this) || scope.Epoch != group.Epoch)
            throw new InvalidOperationException("本次节点持有的信号会话已过期。");
        if (!_channels.TryGetValue(address, out var channel) || !ReferenceEquals(channel.Group, group))
            throw new InvalidOperationException("目标信号不存在或不属于当前协作组。");
        return channel;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var channel in _channels.Values)
            {
                foreach (var waiter in channel.Waiters) waiter.Completion.TrySetCanceled();
                channel.Waiters.Clear(); channel.Permit = false;
            }
        }
    }
}
