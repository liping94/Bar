using Instrument.Interfaces;

namespace Instrument.Models;

/// <summary>源表电压感测接线方式。</summary>
public enum SmuSenseMode
{
    /// <summary>使用输出端子作为本地感测端。</summary>
    TwoWire,
    /// <summary>从器件端额外引出两根感测线。</summary>
    FourWire
}

/// <summary>电流源使用 A 设值、V 限压。电压源使用 V 设值、A 限流。</summary>
/// <param name="Mode">源表输出电流或电压。</param>
/// <param name="ComplianceLimit">相反电气量的保护阈值，电流源单位为 V，电压源单位为 A。</param>
public sealed record SmuSourceSettings(SourceMode Mode, double ComplianceLimit)
{
    /// <summary>与源模式同单位的固定输出量程，空值允许驱动使用自动量程。</summary>
    public double? SourceRange { get; init; }
    /// <summary>设备感测接法，默认为两线本地感测。</summary>
    public SmuSenseMode SenseMode { get; init; }

    internal void Validate()
    {
        if (!Enum.IsDefined(Mode)) throw new ArgumentException("源模式无效。", nameof(Mode));
        if (!Enum.IsDefined(SenseMode)) throw new ArgumentException("接线模式无效。", nameof(SenseMode));
        if (!double.IsFinite(ComplianceLimit) || ComplianceLimit <= 0)
            throw new ArgumentOutOfRangeException(nameof(ComplianceLimit), "保护限值必须为有限正数。");
        if (SourceRange is { } range && (!double.IsFinite(range) || range <= 0))
            throw new ArgumentOutOfRangeException(nameof(SourceRange), "源量程必须为有限正数。");
    }

    internal void ValidateLevel(double level)
    {
        if (!double.IsFinite(level) || SourceRange is { } range && Math.Abs(level) > range)
            throw new ArgumentOutOfRangeException(nameof(level), "设定值必须有限并处于所选源量程内。");
    }
}

/// <summary>电流、电压量程分别使用 A、V，空值使用自动量程。</summary>
public sealed record SmuMeasurementSettings
{
    /// <summary>电流采样量程（A），空值使用自动量程。</summary>
    public double? CurrentRangeAmps { get; init; }
    /// <summary>电压采样量程（V），空值使用自动量程。</summary>
    public double? VoltageRangeVolts { get; init; }
    /// <summary>每次采样的积分时间，以工频电源周期为单位。</summary>
    public double Nplc { get; init; } = 0.001;
    /// <summary>仪器在采样前应用的等待时间。</summary>
    public TimeSpan Delay { get; init; }

    internal void Validate()
    {
        ValidatePositive(Nplc, nameof(Nplc));
        if (Delay < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(Delay), "采样延时不能为负数。");
        if (CurrentRangeAmps is { } current) ValidatePositive(current, nameof(CurrentRangeAmps));
        if (VoltageRangeVolts is { } voltage) ValidatePositive(voltage, nameof(VoltageRangeVolts));
    }

    private static void ValidatePositive(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0)
            throw new ArgumentOutOfRangeException(name, "数值必须为有限正数。");
    }
}

/// <summary>同一个采样点的电流和电压。</summary>
/// <param name="CurrentAmps">有符号的实测电流（A）。</param>
/// <param name="VoltageVolts">有符号的实测电压（V）。</param>
public readonly record struct SmuReading(double CurrentAmps, double VoltageVolts);
