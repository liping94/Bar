using BarChip.Flow.Metadata;
using BarChip.Flow.Scripting;
using FlowEngine;

namespace BarChip.Flow.Configuration;

public sealed record FlowIssue(string Message, Guid? NodeId = null);

/// <summary>验证单路选择的有向无环图：允许分支与汇合，不创建并行任务。</summary>
public sealed class FlowValidator(ActionCatalog catalog, CSharpScriptService scripts)
{
    public static string? ConnectionError(FlowConfiguration configuration, Guid sourceId, Guid targetId,
        FlowConnection? replacing = null, FlowOutput output = FlowOutput.Success)
    {
        var source = configuration.Nodes.FirstOrDefault(n => n.Id == sourceId);
        var target = configuration.Nodes.FirstOrDefault(n => n.Id == targetId);
        if (source is null || target is null) return "连接的节点不存在。";
        if (sourceId == targetId) return "不能连接节点自身。";
        if (source.Kind == FlowNodeKind.End || target.Kind == FlowNodeKind.Start) return "开始节点只能输出，结束节点只能输入。";
        var connections = configuration.Connections.Where(e => !ReferenceEquals(e, replacing)).ToArray();
        if (connections.Any(e => e.SourceId == sourceId && e.SourceOutput == output))
            return "该出口已有后续连接，请先删除原连线。";
        var visited = new HashSet<Guid>();
        var pending = new Stack<Guid>(); pending.Push(targetId);
        while (pending.Count > 0)
        {
            var id = pending.Pop();
            if (id == sourceId) return "连接会形成循环。";
            if (!visited.Add(id)) continue;
            foreach (var edge in connections.Where(e => e.SourceId == id)) pending.Push(edge.TargetId);
        }
        return null;
    }

    public IReadOnlyList<FlowIssue> Validate(FlowConfiguration configuration, bool checkScripts = true,
        CancellationToken cancellationToken = default, FlowActionScope actionScope = FlowActionScope.Station,
        Func<FlowNode, bool>? shouldExecute = null)
    {
        var issues = new List<FlowIssue>();
        if (catalog.Diagnostics.Count > 0) issues.Add(new(ActionCatalog.LoadErrorMessage));
        if (configuration.Nodes is null || configuration.Connections is null
            || configuration.Nodes.Any(n => n is null) || configuration.Connections.Any(e => e is null))
        { issues.Add(new("流程节点或连线集合包含空值。")); return issues; }
        var nodes = configuration.Nodes;
        if (nodes.Any(n => n.Id == Guid.Empty) || nodes.Select(n => n.Id).Distinct().Count() != nodes.Count)
        { issues.Add(new("节点 ID 为空或重复。")); return issues; }
        var map = nodes.ToDictionary(n => n.Id);
        if (nodes.Count(n => n.Kind == FlowNodeKind.Start) != 1) issues.Add(new("流程必须有一个开始节点。"));
        if (nodes.Count(n => n.Kind == FlowNodeKind.End) != 1) issues.Add(new("流程必须有一个结束节点。"));
        foreach (var edge in configuration.Connections)
        {
            if (!map.ContainsKey(edge.SourceId) || !map.ContainsKey(edge.TargetId))
            { issues.Add(new("连线引用了不存在的节点。")); continue; }
            if (!Enum.IsDefined(typeof(FlowOutput), edge.SourceOutput))
                issues.Add(new("连线引用了未知出口。", edge.SourceId));
            var error = ConnectionError(configuration, edge.SourceId, edge.TargetId, edge, edge.SourceOutput);
            if (error is not null) issues.Add(new(error, edge.SourceId));
        }
        foreach (var node in nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Enum.IsDefined(typeof(FlowNodeKind), node.Kind)) issues.Add(new("未知节点类型。", node.Id));
            if (!Enum.IsDefined(typeof(FlowExecutionMode), node.Mode)) issues.Add(new("未知执行方式。", node.Id));
            var incoming = configuration.Connections.Count(e => e.TargetId == node.Id);
            var outgoing = configuration.Connections.Where(e => e.SourceId == node.Id).ToArray();
            if (node.Kind == FlowNodeKind.Start ? incoming != 0 : incoming == 0)
                issues.Add(new("节点输入连线不完整。", node.Id));
            var descriptor = catalog.Find(node.GetActionId());
            if (descriptor is null)
            { issues.Add(new($"节点“{node.Name}”的动作不可用，请重新选择。", node.Id)); continue; }
            if (!descriptor.SupportsScope(actionScope))
                issues.Add(new($"节点“{node.Name}”的动作不适用于当前流程。", node.Id));
            var condition = node.Kind == FlowNodeKind.Action && descriptor.Metadata.IsCondition;
            if (node.Kind != FlowNodeKind.Action && (descriptor.Metadata.IsCondition
                || node.GetActionId() is Actions.WaitSignalAction.Id or Actions.PublishSignalAction.Id))
                issues.Add(new("条件和信号动作请作为独立节点连接，不能绑定到开始或结束处理。", node.Id));
            if (node.Kind == FlowNodeKind.End)
            {
                if (outgoing.Length != 0) issues.Add(new("结束节点不能输出。", node.Id));
            }
            else
            {
                if (outgoing.Count(e => e.SourceOutput == FlowOutput.Success) != 1)
                    issues.Add(new(condition ? "请连接 ✓ 出口。" : "请连接右侧出口。", node.Id));
                if (condition && outgoing.Count(e => e.SourceOutput == FlowOutput.ConditionNotMet) != 1)
                    issues.Add(new("请连接 ✕ 出口。", node.Id));
                if (!condition && outgoing.Any(e => e.SourceOutput == FlowOutput.ConditionNotMet))
                    issues.Add(new("此节点没有条件不满足出口。", node.Id));
                if (node.Kind == FlowNodeKind.Start && outgoing.Any(e => e.SourceOutput != FlowOutput.Success))
                    issues.Add(new("开始节点只提供右侧出口。", node.Id));
                if (descriptor.Metadata.SingleSuccessOutput && outgoing.Any(e => e.SourceOutput != FlowOutput.Success))
                    issues.Add(new($"节点“{node.Name}”只提供右侧出口，不支持条件或错误分支。", node.Id));
            }
            if (!(shouldExecute?.Invoke(node) ?? node.IsEnabled())) continue;
            foreach (var parameter in descriptor.Parameters)
            {
                var value = node.Parameters?.TryGetValue(parameter.Key, out var saved) == true ? saved : parameter.DefaultText;
                if (!parameter.TryConvert(value, out _, out var error)) issues.Add(new(error!, node.Id));
            }
            if (node.Mode != FlowExecutionMode.Script) continue;
            if (node.Kind == FlowNodeKind.Action && !descriptor.SupportsScript)
            { issues.Add(new("该 Action 不支持脚本。", node.Id)); continue; }
            if (checkScripts)
                foreach (var diagnostic in scripts.Check(node.Script ?? "", cancellationToken).Where(d => d.IsError))
                    issues.Add(new($"脚本第 {diagnostic.StartLine} 行：{diagnostic.Message}", node.Id));
        }
        // 分支只选择一条路线；汇合不等待其他前驱，但每条已连接路线都必须最终到达结束。
        var start = nodes.SingleOrDefault(n => n.Kind == FlowNodeKind.Start && nodes.Count(x => x.Kind == FlowNodeKind.Start) == 1);
        var end = nodes.SingleOrDefault(n => n.Kind == FlowNodeKind.End && nodes.Count(x => x.Kind == FlowNodeKind.End) == 1);
        if (start is not null && end is not null)
        {
            var reachable = Walk(start.Id, false);
            var canEnd = Walk(end.Id, true);
            foreach (var node in nodes)
            {
                if (!reachable.Contains(node.Id)) issues.Add(new("节点无法从开始到达。", node.Id));
                if (!canEnd.Contains(node.Id)) issues.Add(new("节点没有通往结束的路线。", node.Id));
            }
        }
        return issues;

        HashSet<Guid> Walk(Guid root, bool reverse)
        {
            var visited = new HashSet<Guid>();
            var pending = new Stack<Guid>(); pending.Push(root);
            while (pending.Count > 0)
            {
                var id = pending.Pop();
                if (!visited.Add(id)) continue;
                foreach (var edge in configuration.Connections.Where(e => reverse ? e.TargetId == id : e.SourceId == id))
                    pending.Push(reverse ? edge.SourceId : edge.TargetId);
            }
            return visited;
        }
    }
}
