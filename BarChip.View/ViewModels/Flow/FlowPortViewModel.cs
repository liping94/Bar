using System.Windows;
using System.Windows.Controls;
using FlowEngine;

namespace BarChip.View.ViewModels.Flow;

/// <summary>
/// 初始化 FlowPortViewModel 实例。
/// </summary>
/// <param name="node">流程节点。</param>
/// <param name="isInput">是否为输入端口。</param>
public sealed class FlowPortViewModel(FlowNodeViewModel node, bool isInput, FlowOutput output = FlowOutput.Success) : BarChip.Share.Localization.LocalizedBindableBase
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

    public FlowOutput Output { get; } = output;
    // 主路线向右，异常处理向下；条件的两个业务出口在右侧上下分开。
    public bool IsPositiveCondition => !IsInput && Node.IsCondition && Output == FlowOutput.Success;
    public int Row => !IsInput && Output == FlowOutput.Error ? 4
        : !IsInput && Node.IsCondition ? Output == FlowOutput.ConditionNotMet ? 3 : 1 : 2;
    public HorizontalAlignment HorizontalAlignment => IsInput ? HorizontalAlignment.Left
        : Output == FlowOutput.Error ? HorizontalAlignment.Center : HorizontalAlignment.Right;
    public VerticalAlignment VerticalAlignment => !IsInput && Output == FlowOutput.Error
        ? VerticalAlignment.Bottom : VerticalAlignment.Center;
    public Orientation Orientation => !IsInput && Output == FlowOutput.Error ? Orientation.Vertical : Orientation.Horizontal;
    public string Symbol => IsInput ? "" : Output switch
    {
        FlowOutput.ConditionNotMet => "✕", FlowOutput.Error => "!", _ => IsPositiveCondition ? "✓" : ""
    };
    public string ToolTip => IsInput ? "输入：连接上一步" : Output switch
    {
        FlowOutput.ConditionNotMet => "✕ 条件不满足时执行（橙色虚线）",
        FlowOutput.Error => "! 动作抛出异常时执行（红色点线）；未连接时流程失败",
        _ => IsPositiveCondition ? "✓ 条件满足时执行（绿色实线）" : "继续执行下一步（蓝色实线）"
    };
    /// <summary>
    /// 连接锚点。
    /// </summary>
    public Point Anchor { get => _anchor; set => SetProperty(ref _anchor, value); }
    /// <summary>
    /// 当前端口是否已连接到其他节点。
    /// </summary>
    public bool IsConnected { get => _connected; set => SetProperty(ref _connected, value); }
}
