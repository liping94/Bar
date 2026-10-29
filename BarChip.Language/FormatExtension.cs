using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace BarChip.Language;

/// <summary>为带参数文案绑定资源格式；语言变化与参数变化都会重新格式化。</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class FormatExtension : MarkupExtension
{
    public string Key { get; set; } = "";
    public BindingBase Value { get; set; } = new Binding();
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new MultiBinding { Converter = new FormatConverter(Key), Mode = BindingMode.OneWay };
        binding.Bindings.Add(Value);
        binding.Bindings.Add(new Binding(nameof(LangService.CurrentLanguage)) { Source = LangService.Instance });
        return binding.ProvideValue(serviceProvider);
    }

    private sealed class FormatConverter(string key) : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
            values[0] == DependencyProperty.UnsetValue ? "" : LangService.Instance.Format(key, values[0]);
        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}

/// <summary>固定选项或元数据的显示翻译；绑定对象和选择值保持原样。</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class DisplayExtension : MarkupExtension
{
    public BindingBase Value { get; set; } = new Binding();
    public bool Messages { get; set; }
    public bool Metric { get; set; }
    public string? NullKey { get; set; }
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new MultiBinding { Converter = new DisplayConverter(Messages, Metric, NullKey), Mode = BindingMode.OneWay };
        binding.Bindings.Add(Value);
        binding.Bindings.Add(new Binding(nameof(LangService.CurrentLanguage)) { Source = LangService.Instance });
        return binding.ProvideValue(serviceProvider);
    }

    private sealed class DisplayConverter(bool messages, bool metric, string? nullKey) : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
            values[0] is null || values[0] == DependencyProperty.UnsetValue
                ? nullKey is null ? "" : LangService.Instance.GetValue(nullKey) : metric
                ? LangService.Instance.TranslateMetric(values[0]?.ToString()) : messages
                ? LangService.Instance.TranslateMessage(values[0]?.ToString())
                : LangService.Instance.TranslateDisplay(values[0]?.ToString());
        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
