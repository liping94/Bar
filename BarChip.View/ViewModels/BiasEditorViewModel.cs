using System.Globalization;
using BarChip.Common.Models.Conditions;
using BarChip.Language;
using BarChip.Share.Localization;

namespace BarChip.View.ViewModels;

public sealed class BiasEditorViewModel : LocalizedBindableBase
{
    private readonly BiasCondition _settings;
    private readonly string _title;
    private readonly Action _changed;
    private string _input;

    public BiasEditorViewModel(BiasCondition settings, string title, Action changed)
    {
        _settings = settings;
        _title = title;
        _changed = changed;
        _input = settings.Value?.ToString("G", CultureInfo.CurrentCulture) ?? "";
    }

    [LocalizedProperty] public string Title => LangService.Instance.GetValue(_title);
    public IReadOnlyList<SoaOption<BiasMode>> Modes { get; } =
        [new(BiasMode.Off, "TestBiasOff"), new(BiasMode.Current, "SoaCurrent"), new(BiasMode.Voltage, "TestBiasVoltage")];
    public bool IsActive => Mode != BiasMode.Off;
    public string Unit => Mode switch
    {
        BiasMode.Current => "mA",
        BiasMode.Voltage => "V",
        _ => ""
    };

    public BiasMode Mode
    {
        get => _settings.Mode;
        set
        {
            if (_settings.Mode == value) return;
            _settings.Mode = value;
            _settings.Value = null;
            _input = "";
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(Input));
            RaisePropertyChanged(nameof(IsActive));
            RaisePropertyChanged(nameof(Unit));
            RaisePropertyChanged(nameof(Error));
            _changed();
        }
    }

    public string Input
    {
        get => _input;
        set
        {
            if (!SetProperty(ref _input, value)) return;
            _settings.Value = IsActive && double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var number)
                && double.IsFinite(number) ? number : null;
            RaisePropertyChanged(nameof(Error));
            _changed();
        }
    }

    [LocalizedProperty] public string? Error => _settings.IsValid ? null : LangService.Instance.GetValue("TestBiasInvalid");
}
