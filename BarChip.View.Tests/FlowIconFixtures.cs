using FlowEngine;

namespace BarChip.View.Tests;

public abstract class IconTestAction : IFlowAction
{
    public string Name => "图标测试";
    public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken) => Task.CompletedTask;
}
[FlowAction("icons.vector", "自定义路径", Display = "自定义用法", IconGeometry = "M0,0 H18 V18 H0 Z M4,4 H14 V14 H4 Z", IconResource = "missing")]
public sealed class VectorIconAction : IconTestAction;
[FlowAction("icons.image", "图片图标", IconResource = "FlowTests.Icons.Sample.png")]
public sealed class ImageIconAction : IconTestAction;
[FlowAction("icons.badpath", "无效路径", IconGeometry = "invalid path", IconResource = "FlowTests.Icons.Sample.png")]
public sealed class BadPathIconAction : IconTestAction;
[FlowAction("icons.missing", "缺失图片", IconResource = "missing")]
public sealed class MissingIconAction : IconTestAction;
[FlowAction("icons.invalidimage", "损坏图片", IconResource = "FlowTests.Icons.Invalid.png")]
public sealed class InvalidImageIconAction : IconTestAction;
