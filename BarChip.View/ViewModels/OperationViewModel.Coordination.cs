using BarChip.Flow.Configuration;
using BarChip.Flow.Actions;
using BarChip.Language;
using BarChip.Flow.Runtime;
using BarChip.View.Conditions;
using Newtonsoft.Json;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
    private FlowSignalSession? _signalSession;
    private Guid? _coordinationModelId;
    private string? _coordinationSignature;
    private readonly HashSet<Guid> _coordinationStations = new();
    private Action<IReadOnlyCollection<Guid>, string>? _signalInvalidated;

    /// <summary>同一型号、料盒共享许可；新建 Runner 不会重新添加初始许可。</summary>
    private FlowSignalSession EnsureSignalSession(ProcessCondition common, IReadOnlyCollection<Guid> startingStations)
    {
        var definitions = common.EnabledStations.Select(s => new FlowStationConfiguration(s.Id,
            s.Info?.Description ?? s.Id.ToString(), s.FlowConfiguration ?? new FlowConfiguration())).ToArray();
        // 只比较执行内容；平移、缩放和节点尺寸变化不会重置现场握手。
        var signature = JsonConvert.SerializeObject(definitions.Select(s => new
        {
            s.Id,
            Nodes = s.Configuration.Nodes.Select(n => new { n.Id, n.Kind, n.ActionId, n.Mode, n.Script, n.Parameters }),
            s.Configuration.Connections
        }));
        if (_signalSession is not null && (_coordinationModelId != _context.ActiveModel?.Id || _coordinationSignature != signature))
        {
            if (IsBusy) throw new InvalidOperationException("流程配置已变化，请等待正在运行的工位停止后重新开始。");
            // 新配置只在整线空闲时应用，不能释放其它工位正在使用的会话。
            DisposeSignalSession();
        }
        if (_signalSession is { } current)
        {
            foreach (var id in startingStations.Where(IsCoordinationBlocked))
            {
                var related = current.RelatedStations(id);
                if (_jobs.Values.Any(j => j.Stations.Any(s => related.Contains(s.Id))))
                    throw new InvalidOperationException("协作工位正在停止，请等待停止完成后重新开始。");
                // 有效组保留现场许可；只有本次启动所涉及的失效组恢复初始许可。
                current.Reset(id);
                AddLog("协作", "相关工位已停止，开始前已恢复协作初始许可。");
            }
            return current;
        }
        ValidateStationSignalParticipation(definitions, common.StationConditions.Where(station => station.Info?.IsEnabled == false));
        var session = new FlowSignalSession(definitions);
        _signalSession = session;
        _coordinationModelId = _context.ActiveModel?.Id;
        _coordinationSignature = signature;
        _coordinationStations.UnionWith(definitions.Select(d => d.Id));
        _signalInvalidated = (ids, reason) => SignalGroupInvalidated(session, ids, reason);
        session.Invalidated += _signalInvalidated;
        return session;
    }

    private static void ValidateStationSignalParticipation(IReadOnlyList<FlowStationConfiguration> enabled,
        IEnumerable<StationCondition> disabledStations)
    {
        var disabled = disabledStations.ToDictionary(station => station.Id);
        if (disabled.Count == 0) return;

        var issues = new List<FlowIssue>();
        var availableTargets = new HashSet<FlowSignalAddress>();
        var lang = LangService.Instance;
        foreach (var station in enabled)
        foreach (var node in station.Configuration.Nodes.Where(n => n.IsEnabled() && n.GetActionId() == PublishSignalAction.Id))
        {
            if (!FlowSignalAddress.TryParse(node.Parameters.GetValueOrDefault(nameof(PublishSignalAction.Target)), out var target)) continue;
            if (disabled.TryGetValue(target.StationId, out var destination))
                issues.Add(new(lang.Format("UiSignalTargetsDisabledStation", station.Name, node.Name, destination.Info?.Description), node.Id));
            else availableTargets.Add(target);
        }

        // 只有发送方全部停用且没有超时或初始许可的等待，才因启用状态在启动前拒绝。
        var disabledSenders = disabled.Values.SelectMany(station => (station.FlowConfiguration?.Nodes ?? [])
            .Where(node => node.IsEnabled() && node.GetActionId() == PublishSignalAction.Id)
            .Select(node => (Station: station, Target: node.Parameters.GetValueOrDefault(nameof(PublishSignalAction.Target)))))
            .Where(sender => FlowSignalAddress.TryParse(sender.Target, out _))
            .ToLookup(sender => FlowSignalAddress.Parse(sender.Target!), sender => sender.Station.Info?.Description);
        foreach (var station in enabled)
        foreach (var node in station.Configuration.Nodes.Where(n => n.IsEnabled() && n.GetActionId() == WaitSignalAction.Id))
        {
            var name = node.Parameters.GetValueOrDefault(nameof(WaitSignalAction.SignalName))?.Trim();
            var signal = new FlowSignalAddress(station.Id, name ?? "");
            var hasTimeout = int.TryParse(node.Parameters.GetValueOrDefault(nameof(WaitSignalAction.TimeoutMilliseconds)), out var timeout) && timeout > 0;
            var hasInitialPermit = bool.TryParse(node.Parameters.GetValueOrDefault(nameof(WaitSignalAction.InitialPermit)), out var permit) && permit;
            if (!hasTimeout && !hasInitialPermit && !availableTargets.Contains(signal) && disabledSenders.Contains(signal))
                issues.Add(new(lang.Format("UiSignalNeedsDisabledStation", station.Name, node.Name,
                    string.Join("、", disabledSenders[signal].Distinct())), node.Id));
        }
        if (issues.Count > 0) throw new FlowConfigurationException(issues);
    }

    private bool IsCoordinationBlocked(Guid stationId) => _signalSession is not null
        && _coordinationStations.Contains(stationId) && _signalSession.IsInvalid(stationId);

    /// <summary>先保留故障工位的失败状态，再取消有信号依赖的任务，独立组继续运行。</summary>
    private void SignalGroupInvalidated(FlowSignalSession source, IReadOnlyCollection<Guid> stationIds, string reason)
    {
        void Apply()
        {
            // 排队的旧通知不能取消恢复后新建的任务，也不能影响新配置的会话。
            if (!ReferenceEquals(_signalSession, source)) return;
            var invalid = stationIds.Where(source.IsInvalid).ToHashSet();
            if (invalid.Count == 0) return;
            foreach (var job in _jobs.Values.Where(j => j.Stations.Any(s => invalid.Contains(s.Id))).ToArray())
                Cancel(job, invalidate: false);
            Message = $"协作已中断，相关工位停止后可重新开始：{reason}";
            AddLog("协作", Message);
            NotifyState();
        }
        if (_dispatcher.CheckAccess()) Apply();
        else _dispatcher.BeginInvoke(new Action(Apply));
    }

    private void DisposeSignalSession()
    {
        if (_signalSession is { } session)
        {
            session.Invalidated -= _signalInvalidated;
            session.Dispose();
        }
        _signalSession = null; _coordinationSignature = null; _coordinationModelId = null;
        _signalInvalidated = null;
        _coordinationStations.Clear();
    }

}
