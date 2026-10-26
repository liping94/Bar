using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Uc;

/// <summary>Resolves a bound resource key while retaining live language switching.</summary>
public static class ResourceText
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
        "Key", typeof(string), typeof(ResourceText), new PropertyMetadata(null, KeyChanged));
    public static string? GetKey(DependencyObject element) => (string?)element.GetValue(KeyProperty);
    public static void SetKey(DependencyObject element, string? value) => element.SetValue(KeyProperty, value);
    private static void KeyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not TextBlock text) return;
        if (e.NewValue is string { Length: > 0 } key) text.SetResourceReference(TextBlock.TextProperty, key);
        else text.SetValue(TextBlock.TextProperty, "");
    }
}
