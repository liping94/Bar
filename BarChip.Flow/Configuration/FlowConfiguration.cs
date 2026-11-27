using BarChip.Flow.Actions;
using FlowEngine;

namespace BarChip.Flow.Configuration;

public enum FlowNodeKind { Start, Action, End }
public enum FlowExecutionMode { BuiltIn, Script }

/// <summary>
/// 只保存声明式配置，不序列化 Action 实例或设备依赖。
/// </summary>
public sealed class FlowNode
{
    /// <summary>
    /// 节点默认及最小高度，为五行端口各预留 20 像素，保证底部异常出口完整显示。
    /// </summary>
    public const double MinimumHeight = 100;

    /// <summary>统一禁用语义，未配置时沿用启用默认值。</summary>
    public bool IsEnabled() => !bool.TryParse(Parameters?.GetValueOrDefault(nameof(BaseAction.Enable)), out var enabled) || enabled;
    /// <summary>
    /// 稳定标识。
    /// </summary>
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>
    /// 种类。
    /// </summary>
    public FlowNodeKind Kind { get; set; } = FlowNodeKind.Action;
    /// <summary>
    /// 动作目录中的稳定标识。
    /// </summary>
    public string ActionId { get; set; } = "";
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; set; } = "";
    /// <summary>
    /// 横坐标。
    /// </summary>
    public double X { get; set; }
    /// <summary>
    /// 纵坐标。
    /// </summary>
    public double Y { get; set; }
    /// <summary>
    /// 宽度。
    /// </summary>
    public double Width { get; set; } = 192;
    /// <summary>
    /// 高度，默认采用可完整显示端口的最小高度。
    /// </summary>
    public double Height { get; set; } = MinimumHeight;
    /// <summary>
    /// 节点执行原生 Action 或 C# 脚本的方式。
    /// </summary>
    public FlowExecutionMode Mode { get; set; }

    /// <summary>
    /// 节点使用的 C# 脚本文本。
    /// </summary>
    public string Script { get; set; } = "";
    // 使用不依赖 CLR 类型名的文本值，按参数元数据转换为实际类型。
    /// <summary>
    /// 按参数属性名保存的编辑文本。
    /// </summary>
    public Dictionary<string, string?> Parameters { get; set; } = new();

    /// <summary>
    /// 判断节点是否配置了可执行内容。
    /// </summary>
    /// <returns>节点是否配置了可执行内容的判断结果。</returns>
    public bool HasExecution() => Kind is FlowNodeKind.Start or FlowNodeKind.Action or FlowNodeKind.End;

    // 未指定边界处理动作时使用默认开始、结束动作。
    /// <summary>
    /// 获取节点实际使用的动作标识。
    /// </summary>
    /// <returns>节点实际使用的动作标识。</returns>
    public string GetActionId() => !string.IsNullOrWhiteSpace(ActionId) ? ActionId : Kind switch
    {
        FlowNodeKind.Start => StartAction.Id,
        FlowNodeKind.End => EndAction.Id,
        _ => ""
    };

    /// <summary>
    /// 复制当前对象及其配置。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public FlowNode Clone() => new()
    {
        Id = Id, Kind = Kind, ActionId = ActionId, Name = Name, X = X, Y = Y, Width = Width, Height = Height,
        Mode = Mode, Script = Script,
        Parameters = new Dictionary<string, string?>(Parameters ?? new())
    };
}

public sealed class FlowConnection
{
    /// <summary>
    /// 流程连线起点的节点标识。
    /// </summary>
    public Guid SourceId { get; set; }

    /// <summary>同一个节点的不同出口可以连接到不同的后续节点。</summary>
    public FlowOutput SourceOutput { get; set; }
    /// <summary>
    /// 流程连线终点的节点标识。
    /// </summary>
    public Guid TargetId { get; set; }
}

public sealed class FlowConfiguration
{
    /// <summary>
    /// 流程节点集合。
    /// </summary>
    public List<FlowNode> Nodes { get; set; } = new();
    /// <summary>
    /// 描述节点执行顺序的流程连线集合。
    /// </summary>
    public List<FlowConnection> Connections { get; set; } = new();
    /// <summary>
    /// 画布视口的横向偏移。
    /// </summary>
    public double ViewportX { get; set; }
    /// <summary>
    /// 画布视口的纵向偏移。
    /// </summary>
    public double ViewportY { get; set; }
    /// <summary>
    /// 画布缩放比例。
    /// </summary>
    public double Zoom { get; set; } = 1;

    /// <summary>
    /// 创建只包含开始和结束节点的空流程。
    /// </summary>
    /// <returns>包含开始节点和结束节点的空流程配置。</returns>
    public static FlowConfiguration CreateEmpty() => new()
    {
        Nodes = new()
        {
            new() { Kind = FlowNodeKind.Start, ActionId = StartAction.Id, Name = "开始", X = 40, Y = 120 },
            new() { Kind = FlowNodeKind.End, ActionId = EndAction.Id, Name = "结束", X = 560, Y = 120 }
        }
    };

    /// <summary>
    /// 复制节点、参数及连线，隔离编辑状态与执行状态。
    /// </summary>
    /// <returns>当前对象的副本。</returns>
    public FlowConfiguration Clone() => new()
    {
        Nodes = (Nodes ?? new()).Select(node => node?.Clone()!).ToList(),
        Connections = (Connections ?? new()).Select(edge => edge is null ? null! : new FlowConnection
            { SourceId = edge.SourceId, SourceOutput = edge.SourceOutput, TargetId = edge.TargetId }).ToList(),
        ViewportX = ViewportX, ViewportY = ViewportY, Zoom = Zoom
    };
}
