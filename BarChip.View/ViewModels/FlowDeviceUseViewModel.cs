using BarChip.Hardware.Abstractions;
using BarChip.View.Services;

namespace BarChip.View.ViewModels;

public sealed class FlowDeviceUseViewModel : IDisposable
{
    public string Key { get; }
    public string Alias { get; }
    public string Error { get; }
    public StationDeviceSummaryViewModel? Summary { get; }
    public FlowDeviceUseViewModel(StationDeviceRequest request, IReadOnlyList<StationDeviceBinding> bindings, HardwareService? hardware)
    {
        Key = request.Key;
        var matches = bindings.Where(b => b.Key.Trim() == request.Key).ToArray();
        var binding = matches.FirstOrDefault();
        Alias = binding?.Alias ?? "";
        Error = matches.Length == 0 ? "当前工位未配置此 Key。" : matches.Length > 1 ? "当前工位存在重复 Key。"
            : binding!.Kind != request.Kind ? $"此 Key 不是 {request.Kind}。" : "";
        if (binding is not null && hardware is not null) Summary = new(binding, hardware);
    }
    public void Dispose() => Summary?.Dispose();
}
