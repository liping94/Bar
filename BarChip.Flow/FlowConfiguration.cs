using BarChip.Flow.Actions;

namespace BarChip.Flow;

public enum FlowNodeKind { Start, Action, End }
public enum FlowExecutionMode { BuiltIn, Script }

/// <summary>只保存声明式配置，不序列化 Action 实例或设备依赖。</summary>
public sealed class FlowNode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public FlowNodeKind Kind { get; set; } = FlowNodeKind.Action;
    public string ActionId { get; set; } = "";
    public string Name { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 192;
    public double Height { get; set; } = 76;
    public FlowExecutionMode Mode { get; set; }
    public string Script { get; set; } = "";
    // 使用不依赖 CLR 类型名的文本值，按参数元数据转换为实际类型。
    public Dictionary<string, string?> Parameters { get; set; } = new();

    public bool HasExecution() => Kind is FlowNodeKind.Start or FlowNodeKind.Action or FlowNodeKind.End;

    // 旧配置没有绑定边界 Action 时也使用默认类，不覆盖已有的自定义绑定或脚本。
    public string GetActionId() => !string.IsNullOrWhiteSpace(ActionId) ? ActionId : Kind switch
    {
        FlowNodeKind.Start => StartAction.Id,
        FlowNodeKind.End => EndAction.Id,
        _ => ""
    };

    public FlowNode Clone() => new()
    {
        Id = Id, Kind = Kind, ActionId = ActionId, Name = Name, X = X, Y = Y, Width = Width, Height = Height,
        Mode = Mode, Script = Script,
        Parameters = new Dictionary<string, string?>(Parameters ?? new())
    };
}

public sealed class FlowConnection
{
    public Guid SourceId { get; set; }
    public Guid TargetId { get; set; }
}

public sealed class FlowConfiguration
{
    public List<FlowNode> Nodes { get; set; } = new();
    public List<FlowConnection> Connections { get; set; } = new();
    public double ViewportX { get; set; }
    public double ViewportY { get; set; }
    public double Zoom { get; set; } = 1;

    public static FlowConfiguration CreateEmpty() => new()
    {
        Nodes = new()
        {
            new() { Kind = FlowNodeKind.Start, ActionId = StartAction.Id, Name = "开始", X = 40, Y = 120 },
            new() { Kind = FlowNodeKind.End, ActionId = EndAction.Id, Name = "结束", X = 560, Y = 120 }
        }
    };

    public FlowConfiguration Clone() => new()
    {
        Nodes = (Nodes ?? new()).Select(node => node?.Clone()!).ToList(),
        Connections = (Connections ?? new()).Select(edge => edge is null ? null! : new FlowConnection
            { SourceId = edge.SourceId, TargetId = edge.TargetId }).ToList(),
        ViewportX = ViewportX, ViewportY = ViewportY, Zoom = Zoom
    };
}
