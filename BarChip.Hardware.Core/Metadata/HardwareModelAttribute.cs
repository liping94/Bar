using Instrument.Interfaces;

namespace BarChip.Hardware.Core;

/// <summary>声明可由应用发现的稳定型号标识和连接能力。</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class HardwareModelAttribute(string id, string displayName) : Attribute
{
    public string Id { get; } = id;
    public string DisplayName { get; } = displayName;
    public InstrumentConnectionMode[] SupportedConnectionModes { get; set; } = Array.Empty<InstrumentConnectionMode>();
}
