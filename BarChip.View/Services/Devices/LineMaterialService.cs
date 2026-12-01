using BarChip.Hardware.Abstractions;

namespace BarChip.View.Services.Devices;

/// <summary>由设备宿主绑定整线物料驱动，生产任务启动时取得本次使用的驱动。</summary>
public sealed class LineMaterialService
{
    private ILineMaterialController? _controller;

    public ILineMaterialController? Controller => Volatile.Read(ref _controller);

    public void Bind(ILineMaterialController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (Interlocked.CompareExchange(ref _controller, controller, null) is not null)
            throw new InvalidOperationException("整线物料控制器已绑定。");
    }

    public void Unbind(ILineMaterialController controller) =>
        Interlocked.CompareExchange(ref _controller, null, controller);
}
