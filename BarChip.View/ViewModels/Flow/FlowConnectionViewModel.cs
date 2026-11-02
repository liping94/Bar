using BarChip.Flow.Configuration;
using System.ComponentModel;
using System.Windows;

namespace BarChip.View.ViewModels.Flow;

public sealed class FlowConnectionViewModel : BarChip.Share.Localization.LocalizedBindableBase
{
    private Point? _previewSource;
    private Point? _previewTarget;
    /// <summary>
    /// 连线的持久化配置。
    /// </summary>
    public FlowConnection Model { get; }
    /// <summary>
    /// 连线的起始端口。
    /// </summary>
    public FlowPortViewModel Source { get; private set; }
    /// <summary>
    /// 连线的目标端口。
    /// </summary>
    public FlowPortViewModel Target { get; private set; }
    /// <summary>
    /// 连线起点在画布中的位置。
    /// </summary>
    public Point SourceAnchor => _previewSource ?? Source.Anchor;
    /// <summary>
    /// 连线终点在画布中的位置。
    /// </summary>
    public Point TargetAnchor => _previewTarget ?? Target.Anchor;
    /// <summary>
    /// 初始化 FlowConnectionViewModel 实例。
    /// </summary>
    /// <param name="model">连线的持久化配置。</param>
    /// <param name="source">连线的起始端口。</param>
    /// <param name="target">连线的目标端口。</param>
    public FlowConnectionViewModel(FlowConnection model, FlowPortViewModel source, FlowPortViewModel target)
    {
        Model = model; Source = source; Target = target;
        ObserveAnchors();
    }
    /// <summary>
    /// 订阅连接两端节点的位置变化。
    /// </summary>
    private void ObserveAnchors()
    {
        PropertyChangedEventManager.AddHandler(Source, AnchorChanged, nameof(FlowPortViewModel.Anchor));
        PropertyChangedEventManager.AddHandler(Target, AnchorChanged, nameof(FlowPortViewModel.Anchor));
    }
    /// <summary>
    /// 在连接锚点变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void AnchorChanged(object? sender, PropertyChangedEventArgs e)
    { RaisePropertyChanged(nameof(SourceAnchor)); RaisePropertyChanged(nameof(TargetAnchor)); }
    /// <summary>
    /// 设置连接端点。
    /// </summary>
    /// <param name="source">连线的起始端口。</param>
    /// <param name="target">连线的目标端口。</param>
    internal void SetEndpoints(FlowPortViewModel source, FlowPortViewModel target)
    {
        PropertyChangedEventManager.RemoveHandler(Source, AnchorChanged, nameof(FlowPortViewModel.Anchor));
        PropertyChangedEventManager.RemoveHandler(Target, AnchorChanged, nameof(FlowPortViewModel.Anchor));
        Source = source; Target = target; ObserveAnchors();
        RaisePropertyChanged(nameof(Source)); RaisePropertyChanged(nameof(Target)); ClearPreview();
    }
    /// <summary>
    /// 临时更新拖动中的连接端点。
    /// </summary>
    /// <param name="source">是否更新连线起点。</param>
    /// <param name="location">节点在画布中的位置。</param>
    internal void PreviewEndpoint(bool source, Point location)
    {
        if (source) _previewSource = location; else _previewTarget = location;
        AnchorChanged(null, new PropertyChangedEventArgs(null));
    }
    /// <summary>
    /// 清除预览数据。
    /// </summary>
    internal void ClearPreview()
    { _previewSource = _previewTarget = null; AnchorChanged(null, new PropertyChangedEventArgs(null)); }
}
