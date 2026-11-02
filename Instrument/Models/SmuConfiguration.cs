using Instrument.Interfaces;

namespace Instrument.Models;

public enum SmuOutputMode { Dc, Pulse }
public enum SmuSenseMode { TwoWire, FourWire }
public enum SmuRunState { Unconfigured, Ready, Running, Completed, Faulted }

/// <summary>扫描值使用当前源模式的 SI 单位（A 或 V），点数包含起点和终点。</summary>
public sealed record SmuSweepConfiguration(double Start, double Stop, int PointCount);
public sealed record SmuTriggerConfiguration
{
    public int? InputLine { get; init; }
    public IReadOnlyList<int> OutputLines { get; init; } = Array.Empty<int>();
    public TimeSpan OutputPulseWidth { get; init; } = TimeSpan.FromTicks(100);
}

/// <summary>一个通道的完整配置。数值使用 A/V，时间使用 TimeSpan。</summary>
public sealed record SmuConfiguration
{
    public SourceMode SourceMode { get; init; } = SourceMode.Current;
    public SmuOutputMode OutputMode { get; init; } = SmuOutputMode.Dc;
    /// <summary>源设定值：电流模式 A，电压模式 V。</summary>
    public double Level { get; init; }
    public double VoltageLimitVolts { get; init; } = 10;
    public double CurrentLimitAmps { get; init; } = 0.001;
    /// <summary>源量程：电流模式 A，电压模式 V；null 使用自动量程。</summary>
    public double? SourceRange { get; init; }
    public double? VoltageRangeVolts { get; init; }
    public double? CurrentRangeAmps { get; init; }
    public double Nplc { get; init; } = 0.001;
    public SmuSenseMode SenseMode { get; init; } = SmuSenseMode.TwoWire;
    public TimeSpan MeasurementDelay { get; init; }
    public TimeSpan PulseWidth { get; init; } = TimeSpan.FromTicks(1000);
    public TimeSpan PulsePeriod { get; init; } = TimeSpan.FromMilliseconds(1);
    public TimeSpan PointInterval { get; init; } = TimeSpan.FromMilliseconds(1);
    public SmuSweepConfiguration? Sweep { get; init; }
    public SmuTriggerConfiguration Trigger { get; init; } = new();
    public TimeSpan? ResultTimeout { get; init; }
    public int MaxResponseBytes { get; init; } = 16 * 1024 * 1024;

    /// <summary>校验通用数值和参数关系，并复制触发集合；设备限制由具体通道校验。</summary>
    internal SmuConfiguration Snapshot()
    {
        if (!Enum.IsDefined(typeof(SourceMode), SourceMode) || !Enum.IsDefined(typeof(SmuOutputMode), OutputMode))
            throw new ArgumentException("源模式或输出模式无效。");
        if (!Enum.IsDefined(typeof(SmuSenseMode), SenseMode)) throw new ArgumentException("接线模式无效。");
        if (!double.IsFinite(Level)) throw new ArgumentException("输出值必须为有限数值。");
        Positive(VoltageLimitVolts, nameof(VoltageLimitVolts));
        Positive(CurrentLimitAmps, nameof(CurrentLimitAmps));
        Positive(Nplc, nameof(Nplc));
        if (SourceRange.HasValue) Positive(SourceRange.Value, nameof(SourceRange));
        if (VoltageRangeVolts.HasValue) Positive(VoltageRangeVolts.Value, nameof(VoltageRangeVolts));
        if (CurrentRangeAmps.HasValue) Positive(CurrentRangeAmps.Value, nameof(CurrentRangeAmps));
        if (MeasurementDelay < TimeSpan.Zero) throw new ArgumentException("采样延时不能为负数。");
        if (OutputMode == SmuOutputMode.Pulse
            && (PulseWidth <= TimeSpan.Zero || PulsePeriod < PulseWidth || MeasurementDelay >= PulseWidth))
            throw new ArgumentException("脉宽必须为正数，周期不得小于脉宽，采样延时必须小于脉宽。");
        if (Sweep is { } sweep)
        {
            if (!double.IsFinite(sweep.Start) || !double.IsFinite(sweep.Stop) || sweep.PointCount is < 2 or > 1000000)
                throw new ArgumentException("扫描起止值必须有限，点数须为 2–1000000。");
            if (PointInterval <= TimeSpan.Zero || OutputMode == SmuOutputMode.Dc && MeasurementDelay >= PointInterval)
                throw new ArgumentException("扫描周期必须为正数，采样延时必须小于扫描周期。");
        }
        if (ResultTimeout is { } timeout && (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > int.MaxValue))
            throw new ArgumentException("结果读取超时无效。");
        if (MaxResponseBytes <= 0) throw new ArgumentException("响应长度上限必须为正数。");
        var peak = Sweep is { } plan ? Math.Max(Math.Abs(plan.Start), Math.Abs(plan.Stop)) : Math.Abs(Level);
        if (SourceRange is { } sourceRange && peak > sourceRange)
            throw new ArgumentException("设定值超出所选源量程。");
        if (Trigger is null || Trigger.OutputLines is null) throw new ArgumentException("触发配置不能为空。");
        if (Trigger.InputLine is < 1
            || Trigger.OutputLines.Any(l => l < 1)
            || Trigger.OutputLines.Distinct().Count() != Trigger.OutputLines.Count
            || Trigger.InputLine is { } input && Trigger.OutputLines.Contains(input)
            || Trigger.OutputPulseWidth <= TimeSpan.Zero)
            throw new ArgumentException("触发线必须为正数，不能重复或同时用作输入与输出。");
        if (OutputMode == SmuOutputMode.Dc && Sweep is null
            && (Trigger.InputLine.HasValue || Trigger.OutputLines.Count > 0))
            throw new NotSupportedException("固定直流输出未接入触发功能。");
        return this with { Trigger = Trigger with { OutputLines = Array.AsReadOnly(Trigger.OutputLines.ToArray()) } };
    }

    private static void Positive(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0) throw new ArgumentOutOfRangeException(name, "数值必须为有限正数。");
    }
}

public sealed record SmuReading(double Setpoint, double CurrentAmps, double VoltageVolts, string RawResponse);
public sealed record SmuResult(string Channel, IReadOnlyList<SmuReading> Points, bool OutputOffConfirmed)
{
    /// <summary>测量响应的完整文本行，仅移除协议结束符，保留空白和设备原始格式。</summary>
    public IReadOnlyList<string> RawResponses { get; init; } = Array.Empty<string>();
}
