namespace BarChip.Common.Models;

/// <summary>流程上下文中的机台测试设置。</summary>
public interface IMachineTestConfiguration
{
    MachineTestSettings MachineTestSettings { get; }
}

public enum BarTestEndMode
{
    ChipCount,
    ConsecutiveVoltageFailurePrompt
}

public enum IdentifierRecognitionMode
{
    ManualWithRules,
    AutomaticVerified,
    AutomaticUnchecked
}

/// <summary>整机共用的测试规则、识别参数和市电频率。</summary>
public sealed class MachineTestSettings : ObservableConfiguration
{
    public BarTestEndMode BarEndMode { get; set => SetProperty(ref field, value); }

    /// <summary>
    /// 当前Bar测试chip数
    /// </summary>
    public int BarTestChipCount { get;
       set => SetProperty(ref field, value);
    }
    public int ConsecutiveVoltageFailureLimit { get; set => SetProperty(ref field, value); } = 3;
    public int ConsecutiveNgAlarmLimit { get; set => SetProperty(ref field, value); } = 50;
    public bool TrayNoMaterialAlarmEnabled { get; set => SetProperty(ref field, value); }

    public IdentifierRecognitionMode RecognitionMode { get; set => SetProperty(ref field, value); }
    public int ChipIdentifierLength { get; set => SetProperty(ref field, value); } = 2;
    public int BarIdentifierLength { get; set => SetProperty(ref field, value); } = 2;

    public bool ChipExistsVisionEnabled { get; set => SetProperty(ref field, value); }
    public int ConsecutiveChipRecognitionFailureLimit { get; set => SetProperty(ref field, value); } = 5;
    public int LineFrequencyHz { get; set => SetProperty(ref field, value); } = 50;

    public bool IsValid() =>
        Enum.IsDefined(typeof(BarTestEndMode), BarEndMode) &&
        Enum.IsDefined(typeof(IdentifierRecognitionMode), RecognitionMode) &&
        !GetInvalidNumericFields().Any();

    public IEnumerable<string> GetInvalidNumericFields()
    {
        if (ConsecutiveVoltageFailureLimit <= 0) yield return nameof(ConsecutiveVoltageFailureLimit);
        if (ConsecutiveNgAlarmLimit <= 0) yield return nameof(ConsecutiveNgAlarmLimit);
        if (ChipIdentifierLength <= 0) yield return nameof(ChipIdentifierLength);
        if (BarIdentifierLength <= 0) yield return nameof(BarIdentifierLength);
        if (ConsecutiveChipRecognitionFailureLimit <= 0) yield return nameof(ConsecutiveChipRecognitionFailureLimit);
        if (LineFrequencyHz <= 0) yield return nameof(LineFrequencyHz);
    }
}
