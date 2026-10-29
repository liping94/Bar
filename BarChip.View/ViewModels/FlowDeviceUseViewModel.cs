using BarChip.Hardware.Abstractions;
using BarChip.View.Services;

namespace BarChip.View.ViewModels;

public sealed class FlowDeviceUseViewModel : IDisposable
{
    /// <summary>
    /// 用于查找或绑定的键。
    /// </summary>
    public string Key { get; }
    /// <summary>
    /// 用户自定义别名。
    /// </summary>
    public string Alias { get; }
    /// <summary>
    /// 错误信息。
    /// </summary>
    public string Error { get; }
    /// <summary>
    /// 摘要信息。
    /// </summary>
    public StationDeviceSummaryViewModel? Summary { get; }
    /// <summary>
    /// 初始化 FlowDeviceUseViewModel 实例。
    /// </summary>
    /// <param name="request">设备请求。</param>
    /// <param name="bindings">绑定集合。</param>
    /// <param name="hardware">硬件访问服务。</param>
    public FlowDeviceUseViewModel(StationDeviceRequest request, IReadOnlyList<StationDeviceBinding> bindings, HardwareService? hardware)
    {
        Key = request.Key;
        var matches = bindings.Where(b => b.Key.Trim() == request.Key).ToArray();
        var binding = matches.FirstOrDefault();
        Alias = binding?.Alias ?? "";
        Error = matches.Length == 0 ? BarChip.Language.LangService.Instance.GetValue("UiThisKeyIsNotConfiguredForTheStation") : matches.Length > 1 ? BarChip.Language.LangService.Instance.GetValue("UiDuplicateKeysInThisStation")
            : binding!.Kind != request.Kind ? BarChip.Language.LangService.Instance.Format("UiThisKeyIsNot0", request.Kind) : "";
        if (binding is not null && hardware is not null) Summary = new(binding, hardware);
    }
    /// <summary>
    /// 释放当前实例使用的资源。
    /// </summary>
    public void Dispose() => Summary?.Dispose();
}
