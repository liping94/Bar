using System.Windows;

namespace BarChip.View.ViewModels.Flow;

/// <summary>
/// 初始化 FlowPortViewModel 实例。
/// </summary>
/// <param name="node">流程节点。</param>
/// <param name="isInput">是否为输入端口。</param>
public sealed class FlowPortViewModel(FlowNodeViewModel node, bool isInput) : BarChip.Share.Localization.LocalizedBindableBase
{
    private Point _anchor;
    private bool _connected;
    /// <summary>
    /// 流程节点。
    /// </summary>
    public FlowNodeViewModel Node { get; } = node;
    /// <summary>
    /// 是否输入值。
    /// </summary>
    public bool IsInput { get; } = isInput;
    /// <summary>
    /// 连接锚点。
    /// </summary>
    public Point Anchor { get => _anchor; set => SetProperty(ref _anchor, value); }
    /// <summary>
    /// 当前端口是否已连接到其他节点。
    /// </summary>
    public bool IsConnected { get => _connected; set => SetProperty(ref _connected, value); }
}
