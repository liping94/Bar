using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using BarChip.Common.Models.Conditions;
using BarChip.View.Conditions;
using BarChip.View.Services.Devices;
using CommunityToolkit.Mvvm.Input;
using AppContext = BarChip.View.Store.AppContext;

namespace BarChip.View.ViewModels;

public partial class TemperatureViewModel : StationPageViewModel
{
    private readonly AppContext _context;
    private TemperatureCondition? _observed;
    private TemperatureDisplaySettings? _observedAppearance, _colorTarget;
    private bool _writing;
    private string _target = "", _lower = "", _upper = "";

    /// <summary>
    /// 初始化 TemperatureViewModel 实例。
    /// </summary>
    /// <param name="context">应用型号与测试参数上下文。</param>
    public TemperatureViewModel(AppContext context) : base(context) => _context = context;
    /// <summary>
    /// 配置参数。
    /// </summary>
    public TemperatureCondition? Parameters => Station?.TemperatureCondition;
    private TemperatureDisplaySettings? Appearance => Station?.TemperatureDisplaySettings;
    /// <summary>
    /// 是否具有工位。
    /// </summary>
    public bool HasStation => Parameters is not null;
    /// <summary>
    /// 是否启用温度控制。
    /// </summary>
    public bool IsControlled => Parameters?.IsControlled == true;
    /// <summary>
    /// 是否不控制温度。
    /// </summary>
    public bool IsUncontrolled => HasStation && !IsControlled;
    /// <summary>
    /// 目标温度。
    /// </summary>
    public string TargetTemperature { get => _target; set { if (SetProperty(ref _target, value)) WriteNumbers(); } }
    /// <summary>
    /// 温度允许的下偏差。
    /// </summary>
    public string LowerTolerance { get => _lower; set { if (SetProperty(ref _lower, value)) WriteNumbers(); } }
    /// <summary>
    /// 温度允许的上偏差。
    /// </summary>
    public string UpperTolerance { get => _upper; set { if (SetProperty(ref _upper, value)) WriteNumbers(); } }
    /// <summary>
    /// 错误说明。
    /// </summary>
    public string ErrorMessage => Parameters?.GetValidationError(Appearance) ?? "";
    /// <summary>
    /// 是否具有错误信息。
    /// </summary>
    public bool HasError => ErrorMessage.Length > 0;
    /// <summary>
    /// 指定日期范围的生产统计。
    /// </summary>
    [Language.LocalizedProperty] public string RangeSummary => !IsControlled ? Language.LangService.Instance.GetValue("UiTemperatureControlIsOffForThisStationEnteredParameters")
        : HasError ? Language.LangService.Instance.GetValue("UiEnterValidParametersToSeeTheAllowedTemperatureRange")
        : $"{Parameters!.TargetTemperature + Parameters.LowerTolerance:0.####} ～ {Parameters.TargetTemperature + Parameters.UpperTolerance:0.####} ℃";
    /// <summary>
    /// 十六进制颜色文本。
    /// </summary>
    public string ColorHex => Appearance?.DisplayColor?.ToUpperInvariant() ?? TemperatureDisplaySettings.DefaultDisplayColor;
    /// <summary>
    /// 界面说明文字画刷。
    /// </summary>
    public SolidColorBrush DisplayBrush => ColorBrush(ColorHex);
    /// <summary>
    /// 预览数据画刷。
    /// </summary>
    public SolidColorBrush PreviewBrush => IsColorPickerOpen && ColorDraft is { } draft
        ? new SolidColorBrush(Color.FromRgb(draft.Color.R, draft.Color.G, draft.Color.B)) : DisplayBrush;
    /// <summary>
    /// 是否打开颜色选择器。
    /// </summary>
    public bool IsColorPickerOpen
    {
        get;
        set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(PreviewBrush)); }
    }
    /// <summary>
    /// 颜色编辑草稿。
    /// </summary>
    public SolidColorBrush ColorDraft
    {
        get;
        set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(PreviewBrush)); }
    } = ColorBrush(TemperatureDisplaySettings.DefaultDisplayColor);

    /// <summary>
    /// 在工位切换后加载该工位的配置。
    /// </summary>
    /// <param name="station">工位。</param>
    protected override void OnStationChanged(StationCondition? station)
    {
        CancelColor();
        if (_observed is not null) PropertyChangedEventManager.RemoveHandler(_observed, ParametersChanged, "");
        if (_observedAppearance is not null) PropertyChangedEventManager.RemoveHandler(_observedAppearance, AppearanceChanged, "");
        if (station is not null)
        {
            station.TemperatureCondition ??= new();
            station.TemperatureDisplaySettings ??= new();
        }
        _observed = Parameters;
        _observedAppearance = Appearance;
        if (_observed is not null) PropertyChangedEventManager.AddHandler(_observed, ParametersChanged, "");
        if (_observedAppearance is not null) PropertyChangedEventManager.AddHandler(_observedAppearance, AppearanceChanged, "");
        ReadNumbers();
        RaisePropertyChanged(nameof(Parameters));
        Refresh();
        OpenColorPickerCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// 将数值转换为界面或协议要求的文本。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    private static string Format(double? value) => value?.ToString("G", CultureInfo.CurrentCulture) ?? "";
    /// <summary>
    /// 将文本解析为配置或数值。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <returns>解析后的可空数值。</returns>
    private static double? Parse(string value) => double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out var n)
        && double.IsFinite(n) ? n : null;
    /// <summary>
    /// 将温度模型数值转换为编辑文本。
    /// </summary>
    private void ReadNumbers()
    {
        _target = Format(Parameters?.TargetTemperature); _lower = Format(Parameters?.LowerTolerance); _upper = Format(Parameters?.UpperTolerance);
        foreach (var name in new[] { nameof(TargetTemperature), nameof(LowerTolerance), nameof(UpperTolerance) }) RaisePropertyChanged(name);
    }
    /// <summary>
    /// 将已验证的温度编辑文本写回模型。
    /// </summary>
    private void WriteNumbers()
    {
        if (Parameters is null) return;
        _writing = true;
        try { Parameters.TargetTemperature = Parse(_target); Parameters.LowerTolerance = Parse(_lower); Parameters.UpperTolerance = Parse(_upper); }
        finally { _writing = false; }
        Edited();
    }
    /// <summary>
    /// 在测试参数修改后同步引用并标记草稿。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void ParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_writing) return;
        if (e.PropertyName is nameof(TemperatureCondition.TargetTemperature) or nameof(TemperatureCondition.LowerTolerance) or nameof(TemperatureCondition.UpperTolerance)) ReadNumbers();
        Edited();
    }
    /// <summary>颜色只修改界面配置，仍通知工位卡片刷新和保存草稿。</summary>
    private void AppearanceChanged(object? sender, PropertyChangedEventArgs e) => Edited();
    /// <summary>
    /// 标记编辑内容变化并刷新相关状态。
    /// </summary>
    private void Edited()
    {
        Refresh();
        if (Station is { } station) _context.NotifyStationConfigurationChanged(station.Id);
    }
    /// <summary>
    /// 刷新界面或缓存中的当前状态。
    /// </summary>
    private void Refresh()
    {
        foreach (var name in new[] { nameof(HasStation), nameof(IsControlled), nameof(IsUncontrolled), nameof(ErrorMessage), nameof(HasError),
            nameof(RangeSummary), nameof(ColorHex), nameof(DisplayBrush), nameof(PreviewBrush) }) RaisePropertyChanged(name);
    }
    /// <summary>
    /// 根据温度条件的颜色配置创建画刷。
    /// </summary>
    /// <param name="color">颜色。</param>
    /// <returns>根据配置创建的绘制画刷。</returns>
    private static SolidColorBrush ColorBrush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
            TemperatureDisplaySettings.IsValidColor(color) ? color : TemperatureDisplaySettings.DefaultDisplayColor));
        brush.Freeze(); return brush;
    }
    /// <summary>
    /// 打开颜色选择器。
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasStation))]
    private void OpenColorPicker()
    {
        _colorTarget = Appearance;
        ColorDraft = DisplayBrush.Clone();
        IsColorPickerOpen = true;
    }
    /// <summary>
    /// 确认颜色。
    /// </summary>
    [RelayCommand]
    private void ConfirmColor()
    {
        if (IsColorPickerOpen && ReferenceEquals(_colorTarget, Appearance) && _colorTarget is not null && ColorDraft is SolidColorBrush brush)
            _colorTarget.DisplayColor = $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}";
        CancelColor();
    }
    /// <summary>
    /// 取消颜色。
    /// </summary>
    [RelayCommand]
    private void CancelColor() { IsColorPickerOpen = false; _colorTarget = null; }
}
