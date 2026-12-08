using System.Globalization;
using BarChip.Common.Models.Conditions;
using BarChip.Language;
using BarChip.Share.Localization;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;

namespace BarChip.View.ViewModels;

/// <summary>承载独立的 IRVR 定点草稿，确认前只校验输入，不修改工位条件。</summary>
public sealed partial class IrVrPointEditorDialogViewModel : LocalizedBindableBase, IDialogResultable<bool>
{
    private readonly IrVrCondition _condition;
    private IrVrTestType _type;
    private bool _showErrors;

    public IrVrPointEditorDialogViewModel(IrVrCondition condition, IrVrPointCondition? point, int index,
        IrVrTestType defaultType)
    {
        _condition = condition;
        OriginalPoint = point;
        _type = point?.Type ?? defaultType;
        Name = point?.Name ?? NextName(Type);
        ValueText = point?.Value.ToString("R", CultureInfo.CurrentCulture) ?? "";
        IndexText = index.ToString(CultureInfo.CurrentCulture);
    }

    internal IrVrPointCondition? OriginalPoint { get; }
    internal double Setpoint { get; private set; }
    internal int Position { get; private set; }
    private int MaxIndex => _condition.Points.Count + (OriginalPoint is null ? 1 : 0);
    public bool Result { get; set; }
    public Action? CloseAction { get; set; }

    [LocalizedProperty]
    public string Title => LangService.Instance.GetValue(OriginalPoint is null ? "IrVrNewPoint" : "IrVrEditPoint");
    [LocalizedProperty]
    public string ConfirmText => LangService.Instance.GetValue(OriginalPoint is null ? "UiAdd" : "UiSaveChanges");

    public IReadOnlyList<IrVrTestType> PointTypes { get; } = [IrVrTestType.Ir, IrVrTestType.Vr];
    public IrVrTestType Type
    {
        get => _type;
        set
        {
            if (!SetProperty(ref _type, value)) return;
            if (OriginalPoint is null) Name = NextName(value);
            RaisePropertyChanged(nameof(Unit));
            RaisePropertyChanged(nameof(ValueLabel));
            RaisePropertyChanged(nameof(NameError));
        }
    }

    public string Unit => Type == IrVrTestType.Ir ? "V" : "μA";
    [LocalizedProperty]
    public string ValueLabel => LangService.Instance.GetValue(Type == IrVrTestType.Ir
        ? "IrVrSpecifiedVoltage" : "IrVrSpecifiedCurrent");

    public string Name
    {
        get;
        set
        {
            if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(NameError));
        }
    }

    public string ValueText
    {
        get;
        set
        {
            if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(ValueError));
        }
    }

    public string IndexText
    {
        get;
        set
        {
            if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(IndexError));
        }
    }

    [LocalizedProperty]
    public string? NameError
    {
        get
        {
            if (!_showErrors) return null;
            if (string.IsNullOrWhiteSpace(Name)) return LangService.Instance.GetValue("IrVrPointNameRequired");
            return _condition.HasPointName(Type, Name, OriginalPoint)
                ? LangService.Instance.GetValue("IrVrPointNameDuplicate")
                : null;
        }
    }

    [LocalizedProperty]
    public string? ValueError => _showErrors && !TryParseValue(out _) ? LangService.Instance.GetValue("IrVrFiniteValue") : null;
    [LocalizedProperty]
    public string? IndexError => _showErrors && !TryParseIndex(out _)
        ? LangService.Instance.Format("IrVrPointIndexRange", MaxIndex)
        : null;

    [RelayCommand]
    private void Confirm()
    {
        _showErrors = true;
        RaisePropertyChanged(nameof(NameError));
        RaisePropertyChanged(nameof(ValueError));
        RaisePropertyChanged(nameof(IndexError));
        if (NameError is not null || !TryParseValue(out var value) || !TryParseIndex(out var index)) return;

        Setpoint = value;
        Position = index - 1;
        Close(true);
    }

    [RelayCommand]
    private void Cancel() => Close(false);

    private void Close(bool result)
    {
        Result = result;
        var close = CloseAction;
        CloseAction = null;
        close?.Invoke();
    }

    private bool TryParseValue(out double value)
        => double.TryParse(ValueText, NumberStyles.Float, CultureInfo.CurrentCulture, out value) && double.IsFinite(value);

    private bool TryParseIndex(out int index)
        => int.TryParse(IndexText, NumberStyles.Integer, CultureInfo.CurrentCulture, out index) && index >= 1 && index <= MaxIndex;

    private string NextName(IrVrTestType type)
    {
        var index = 1;
        while (_condition.HasPointName(type, $"{type}{index}")) index++;
        return $"{type}{index}";
    }
}
