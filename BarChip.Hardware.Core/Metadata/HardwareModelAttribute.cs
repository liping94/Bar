using BarChip.Hardware.Core.Interfaces;

namespace BarChip.Hardware.Core.Metadata;

/// <summary>声明可由应用离线发现的型号信息。</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class HardwareModelAttribute(string id, string displayName) : Attribute
{
    public string Id { get; } = id;
    public string DisplayName { get; } = displayName;
    public InstrumentConnectionMode[] SupportedConnectionModes { get; set; } = [];

    /// <summary>源表型号已确认的物理通道数；未确认时省略，默认值为 0。</summary>
    public int PhysicalChannelCount { get; set; }
}
