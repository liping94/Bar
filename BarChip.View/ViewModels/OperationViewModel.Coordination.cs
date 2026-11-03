using BarChip.Flow.Configuration;
using BarChip.Flow.Runtime;
using BarChip.PermissionControl;
using BarChip.View.Conditions;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json;

namespace BarChip.View.ViewModels;

public partial class OperationViewModel
{
    private FlowSignalSession? _signalSession;
    private Guid? _coordinationModelId;
    private string? _coordinationSignature;
    private readonly HashSet<Guid> _coordinationStations = new();

    /// <summary>同一型号、料盒共享许可；新建 Runner 不会重新添加初始许可。</summary>
    private FlowSignalSession EnsureSignalSession(ProcessCondition common)
    {
        var definitions = common.StationConditions.Select(s => new FlowStationConfiguration(s.Id,
            s.Info?.Description ?? s.Id.ToString(), s.FlowConfiguration ?? FlowConfiguration.CreateEmpty())).ToArray();
        // 只比较执行内容；平移、缩放和节点尺寸变化不会重置现场握手。
        var signature = JsonConvert.SerializeObject(definitions.Select(s => new
        {
            s.Id,
            Nodes = s.Configuration.Nodes.Select(n => new { n.Id, n.Kind, n.ActionId, n.Mode, n.Script, n.Parameters }),
            s.Configuration.Connections
        }));
        if (_signalSession is not null && _coordinationModelId != _context.ActiveModel?.Id) DisposeSignalSession();
        if (_signalSession is not null)
        {
            if (_coordinationSignature != signature)
                throw new InvalidOperationException("流程配置已变化，请在工位停止后点击“重置协作”，再使用新的流程运行。");
            return _signalSession;
        }
        var session = new FlowSignalSession(definitions);
        _signalSession = session;
        _coordinationModelId = _context.ActiveModel?.Id;
        _coordinationSignature = signature;
        _coordinationStations.UnionWith(definitions.Select(d => d.Id));
        session.Invalidated += SignalGroupInvalidated;
        return session;
    }

    private bool IsCoordinationBlocked(Guid stationId) => _signalSession is not null
        && _coordinationStations.Contains(stationId) && _signalSession.IsInvalid(stationId);

    /// <summary>先保留故障工位的失败状态，再取消有信号依赖的任务，独立组继续运行。</summary>
    private void SignalGroupInvalidated(IReadOnlyCollection<Guid> stationIds, string reason)
    {
        void Apply()
        {
            foreach (var job in _jobs.Values.Where(j => j.Stations.Any(s => stationIds.Contains(s.Id))).ToArray())
                Cancel(job, invalidate: false);
            Message = $"协作已失效，相关工位停止后请重置协作：{reason}";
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
            session.Invalidated -= SignalGroupInvalidated;
            session.Dispose();
        }
        _signalSession = null; _coordinationSignature = null; _coordinationModelId = null;
        _coordinationStations.Clear();
    }

    private bool CanResetCoordination() => IsReady && !_savingSettings && !_switchingModel
        && PermissionSession.Current.CanAccess(ApplicationPermissions.Operation + ".Stations")
        && _signalSession is not null && (!IsBusy || _coordinationStations.Any(id => IsCoordinationBlocked(id)
            && !_jobs.Values.Any(j => j.Stations.Any(s => _signalSession.RelatedStations(id).Contains(s.Id)))));

    /// <summary>只重置已经停止的失效组。整线空闲时可主动重新建立协作配置。</summary>
    [RelayCommand(CanExecute = nameof(CanResetCoordination))]
    private void ResetCoordination()
    {
        if (!CanResetCoordination()) return;
        if (!IsBusy) DisposeSignalSession();
        else
        {
            var reset = new HashSet<Guid>();
            foreach (var id in _coordinationStations.Where(IsCoordinationBlocked))
            {
                var related = _signalSession!.RelatedStations(id);
                if (reset.Contains(id) || _jobs.Values.Any(j => j.Stations.Any(s => related.Contains(s.Id)))) continue;
                _signalSession.Reset(id);
                reset.UnionWith(related);
            }
        }
        Message = "";
        AddLog("协作", "协作已重置，将按配置的初始许可继续运行。");
        NotifyState();
    }
}
