using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

/// <summary>工位发散角测试条件。角度用 °，时间用 μs，电流用 mA，电压用 V。</summary>
public sealed class DivergenceCondition : ObservableConfiguration, IConditionValidatable
{
    /// <inheritdoc />
    public IEnumerable<ConditionValidationIssue> ValidateCondition(int? index = null)
    {
        foreach (var (fieldName, messageKey) in GetValidationErrors())
            yield return new("TsvMenuDivergence", messageKey,
                "发散角测试条件包含无效的工作参数、计算条件或加电时序。",
                Field: fieldName, IsSectionKeyResource: true);
    }
    public bool Enabled { get; set => SetProperty(ref field, value); }
    public double StartAngle { get; set => SetProperty(ref field, value); }
    public double EndAngle { get; set => SetProperty(ref field, value); } = 90;
    public double PeakPowerRatio { get; set => SetProperty(ref field, value); } = 50;
    public int MovingAveragePoints { get; set => SetProperty(ref field, value); } = 3;

    public LivTimingMode TimingMode
    {
        get;
        set
        {
            if (!SetProperty(ref field, value)) return;
            RaisePropertyChanged(nameof(IsContinuous));
            RaisePropertyChanged(nameof(IsPulse));
        }
    } = LivTimingMode.Continuous;

    public double PulseWidth { get; set => SetProperty(ref field, value); } = 200;
    public double PulsePeriod { get; set => SetProperty(ref field, value); } = 2000;
    public double ContinuousPeriod { get; set => SetProperty(ref field, value); } = 2000;

    /// <summary>启用时，加电电流取 Ith 加上 LdCurrent；否则直接取 LdCurrent。</summary>
    public bool UseIthOffset { get; set => SetProperty(ref field, value); }
    public double LdCurrent { get; set => SetProperty(ref field, value); } = 50;
    public bool EaBiased { get; set => SetProperty(ref field, value); }
    public double EaVoltage { get; set => SetProperty(ref field, value); }
    public bool SoaEnabled { get; set => SetProperty(ref field, value); }
    public double SoaCurrent { get; set => SetProperty(ref field, value); }
    public InstrumentRange? PowerRange { get; set => SetProperty(ref field, value); }

    [JsonIgnore] public bool IsContinuous => TimingMode == LivTimingMode.Continuous;
    [JsonIgnore] public bool IsPulse => TimingMode == LivTimingMode.Pulse;

    /// <summary>字段提示、统一保存和运行快照共用的校验。关闭选项时保留输入值。</summary>
    public IEnumerable<(string Field, string MessageKey)> GetValidationErrors()
    {
        if (!Enabled) yield break;
        if (!double.IsFinite(StartAngle))
            yield return (nameof(StartAngle), "DivergenceFiniteValue");
        if (!double.IsFinite(EndAngle) || EndAngle <= StartAngle)
            yield return (nameof(EndAngle), "DivergenceEndAfterStart");
        if (!double.IsFinite(PeakPowerRatio) || PeakPowerRatio <= 0 || PeakPowerRatio > 100)
            yield return (nameof(PeakPowerRatio), "DivergencePeakRatioBounds");
        if (MovingAveragePoints < 1)
            yield return (nameof(MovingAveragePoints), "DivergencePositivePoints");
        if (!Enum.IsDefined(TimingMode))
            yield return (nameof(TimingMode), "DivergenceInvalidTimingMode");
        if (IsContinuous && !IsPositive(ContinuousPeriod))
            yield return (nameof(ContinuousPeriod), "DivergencePositiveTime");
        if (IsPulse)
        {
            if (!IsPositive(PulseWidth))
                yield return (nameof(PulseWidth), "DivergencePositiveTime");
            if (!IsPositive(PulsePeriod))
                yield return (nameof(PulsePeriod), "DivergencePositiveTime");
            else if (PulsePeriod < PulseWidth)
                yield return (nameof(PulsePeriod), "SoaPeriodAtLeastWidth");
        }
        if (!double.IsFinite(LdCurrent) || (!UseIthOffset && LdCurrent < 0))
            yield return (nameof(LdCurrent), UseIthOffset ? "DivergenceFiniteValue" : "DivergenceNonnegativeCurrent");
        if (EaBiased && !double.IsFinite(EaVoltage))
            yield return (nameof(EaVoltage), "DivergenceFiniteValue");
        if (SoaEnabled && (!double.IsFinite(SoaCurrent) || SoaCurrent < 0))
            yield return (nameof(SoaCurrent), "DivergenceNonnegativeCurrent");
    }

    private static bool IsPositive(double value) => double.IsFinite(value) && value > 0;
}
