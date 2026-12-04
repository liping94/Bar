using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

public enum BiasMode { Off, Current, Voltage }

/// <summary>每个通道只有一个偏置值，电流以 mA 记录，电压以 V 记录。</summary>
public sealed class BiasCondition
{
    [DataField("Mode", "TestBiasMode")]
    public BiasMode Mode { get; set; }
    public double? Value { get; set; }

    // CSV 分列使用固定单位，模板可跨不同偏置模式复用。
    [JsonIgnore, DataField("Current", "SoaCurrent", Unit = "mA")]
    public double? CurrentMa => Mode == BiasMode.Current ? Value : null;
    [JsonIgnore, DataField("Voltage", "TestBiasVoltage", Unit = "V")]
    public double? VoltageV => Mode == BiasMode.Voltage ? Value : null;

    [JsonIgnore]
    public bool IsValid => Mode switch
    {
        BiasMode.Off => Value is null,
        BiasMode.Current or BiasMode.Voltage => Value is { } value && double.IsFinite(value),
        _ => false
    };
}
