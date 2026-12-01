namespace BarChip.Common.Models;

/// <summary>Action 和脚本可读取的测试计划参数。</summary>
public interface ITestPlanSettings
{
    CommonTestSettings CommonTestSettings { get; }

    /// <summary>当前料盒规格中每根 Bar 的 Chip 数。</summary>
    int ChipsPerBar { get; }
}

/// <summary>测试计划共用条件。Chip 尺寸和 NG 打点偏移用 μm，首颗识别偏移用像素，电流用 mA，电压用 V。</summary>
public sealed class CommonTestSettings : ObservableConfiguration
{
    public double ChipCavityLength { get; set => SetProperty(ref field, value); } = 1000;
    public double ChipWidth { get; set => SetProperty(ref field, value); } = 250;
    public double ChipThickness { get; set => SetProperty(ref field, value); } = 100;
    public int ChipsPerAlignment { get; set => SetProperty(ref field, value); } = 1;
    public int FirstChipMovePixels { get; set => SetProperty(ref field, value); } = 1525;
    public bool MarkNgChip { get; set => SetProperty(ref field, value); }

    /// <summary>正值向左，负值向右。</summary>
    public double NgMarkOffset { get; set => SetProperty(ref field, value); }

    public double ChipVoltageMinimum { get; set => SetProperty(ref field, value); } = 0.5;
    public double ChipVoltageMaximum { get; set => SetProperty(ref field, value); } = 3;
    public bool LivConstantCurrentCheckEnabled { get; set => SetProperty(ref field, value); }
    public double LivConstantCurrent { get; set => SetProperty(ref field, value); } = 10;
    public double LivConstantCurrentNgMaxVoltage { get; set => SetProperty(ref field, value); } = 4;

    /// <summary>字段提示、计划保存和运行快照共用的校验。</summary>
    public IEnumerable<(string Field, string MessageKey)> GetValidationErrors()
    {
        if (!IsPositive(ChipCavityLength)) yield return (nameof(ChipCavityLength), "CommonTestPositiveValue");
        if (!IsPositive(ChipWidth)) yield return (nameof(ChipWidth), "CommonTestPositiveValue");
        if (!IsPositive(ChipThickness)) yield return (nameof(ChipThickness), "CommonTestPositiveValue");
        if (ChipsPerAlignment < 1) yield return (nameof(ChipsPerAlignment), "CommonTestPositiveValue");
        if (FirstChipMovePixels < 0) yield return (nameof(FirstChipMovePixels), "CommonTestNonnegativeValue");
        if (!double.IsFinite(NgMarkOffset)) yield return (nameof(NgMarkOffset), "CommonTestFiniteValue");
        if (!double.IsFinite(ChipVoltageMinimum)) yield return (nameof(ChipVoltageMinimum), "CommonTestFiniteValue");
        if (!double.IsFinite(ChipVoltageMaximum)) yield return (nameof(ChipVoltageMaximum), "CommonTestFiniteValue");
        else if (ChipVoltageMaximum < ChipVoltageMinimum) yield return (nameof(ChipVoltageMaximum), "CommonTestVoltageOrder");
        if (!double.IsFinite(LivConstantCurrent) || LivConstantCurrent < 0 || (LivConstantCurrentCheckEnabled && LivConstantCurrent == 0))
            yield return (nameof(LivConstantCurrent), LivConstantCurrentCheckEnabled ? "CommonTestPositiveValue" : "CommonTestNonnegativeValue");
        if (!double.IsFinite(LivConstantCurrentNgMaxVoltage))
            yield return (nameof(LivConstantCurrentNgMaxVoltage), "CommonTestFiniteValue");
    }

    private static bool IsPositive(double value) => double.IsFinite(value) && value > 0;
}
