namespace BarChip.Flow;

public sealed record FlowIssue(string Message, Guid? NodeId = null);

public sealed class FlowValidator(ActionCatalog catalog, CSharpScriptService scripts)
{
    public static string? ConnectionError(FlowConfiguration configuration, Guid sourceId, Guid targetId, FlowConnection? replacing = null)
    {
        var source = configuration.Nodes.FirstOrDefault(n => n.Id == sourceId);
        var target = configuration.Nodes.FirstOrDefault(n => n.Id == targetId);
        if (source is null || target is null) return "连接的节点不存在。";
        if (sourceId == targetId) return "不能连接节点自身。";
        if (source.Kind == FlowNodeKind.End || target.Kind == FlowNodeKind.Start) return "开始节点只能输出，结束节点只能输入。";
        var connections = configuration.Connections.Where(e => !ReferenceEquals(e, replacing)).ToArray();
        if (connections.Any(e => e.SourceId == sourceId)) return "该节点已有后续连接，请先删除原连线。";
        if (connections.Any(e => e.TargetId == targetId)) return "目标节点已有前序连接，请先删除原连线。";
        var visited = new HashSet<Guid>();
        var pending = new Stack<Guid>();
        pending.Push(targetId);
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
        CancellationToken cancellationToken = default)
    {
        var issues = catalog.Diagnostics.Select(message => new FlowIssue(message)).ToList();
        if (configuration.Nodes is null || configuration.Connections is null
            || configuration.Nodes.Any(n => n is null) || configuration.Connections.Any(e => e is null))
        { issues.Add(new("流程节点或连线集合包含空值。")); return issues; }
        var nodes = configuration.Nodes;
        if (nodes.Any(n => n.Id == Guid.Empty) || nodes.Select(n => n.Id).Distinct().Count() != nodes.Count)
        { issues.Add(new("节点 ID 为空或重复。")); return issues; }
        var map = nodes.ToDictionary(n => n.Id);
        if (nodes.Count(n => n.Kind == FlowNodeKind.Start) != 1) issues.Add(new("流程必须有一个开始节点。"));
        if (nodes.Count(n => n.Kind == FlowNodeKind.End) != 1) issues.Add(new("流程必须有一个结束节点。"));
        if (!nodes.Any(n => n.HasExecution())) issues.Add(new("流程至少需要一个 Action 或开始、结束处理。"));
        foreach (var edge in configuration.Connections)
        {
            if (!map.ContainsKey(edge.SourceId) || !map.ContainsKey(edge.TargetId)) issues.Add(new("连线引用了不存在的节点。"));
            if (edge.SourceId == edge.TargetId) issues.Add(new("节点不能连接自身。", edge.SourceId));
        }
        foreach (var node in nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Enum.IsDefined(typeof(FlowNodeKind), node.Kind)) issues.Add(new("未知节点类型。", node.Id));
            var inputs = configuration.Connections.Count(e => e.TargetId == node.Id);
            var outputs = configuration.Connections.Count(e => e.SourceId == node.Id);
            if (inputs != (node.Kind == FlowNodeKind.Start ? 0 : 1)
                || outputs != (node.Kind == FlowNodeKind.End ? 0 : 1))
                issues.Add(new($"“{node.Name}”的连线不完整或存在分支。", node.Id));
            if (!Enum.IsDefined(typeof(FlowExecutionMode), node.Mode)) issues.Add(new("未知执行方式。", node.Id));
            if (!node.HasExecution()) continue;
            var descriptor = catalog.Find(node.GetActionId());
            if (descriptor is null)
            { issues.Add(new($"找不到 Action：{node.GetActionId()}。", node.Id)); continue; }
            foreach (var parameter in descriptor?.Parameters ?? Array.Empty<FlowParameterDescriptor>())
            {
                var text = node.Parameters?.TryGetValue(parameter.Key, out var saved) == true ? saved : parameter.DefaultText;
                if (!parameter.TryConvert(text, out _, out var error)) issues.Add(new(error!, node.Id));
            }
            if (node.Mode != FlowExecutionMode.Script) continue;
            if (node.Kind == FlowNodeKind.Action && descriptor?.SupportsScript != true)
            { issues.Add(new("该 Action 不支持脚本。", node.Id)); continue; }
            if (checkScripts)
            {
                foreach (var diagnostic in scripts.Check(node.Script ?? "", cancellationToken).Where(d => d.IsError))
                    issues.Add(new($"脚本第 {diagnostic.StartLine} 行：{diagnostic.Message}", node.Id));
            }
        }
        // 从开始节点走一遍，检查环、孤立节点和终点可达性。
        var start = nodes.FirstOrDefault(n => n.Kind == FlowNodeKind.Start);
        if (start is not null)
        {
            var visited = new HashSet<Guid>();
            var current = start;
            while (current is not null)
            {
                if (!visited.Add(current.Id)) { issues.Add(new("流程存在循环。", current.Id)); break; }
                var edge = configuration.Connections.FirstOrDefault(e => e.SourceId == current.Id);
                current = edge is not null && map.TryGetValue(edge.TargetId, out var next) ? next : null;
            }
            foreach (var node in nodes.Where(n => !visited.Contains(n.Id)))
                issues.Add(new($"“{node.Name}”不在开始到结束的路径上。", node.Id));
        }
        return issues;
    }
}
