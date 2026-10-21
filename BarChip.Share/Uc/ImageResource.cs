using System.Windows;
using System.Windows.Controls;

namespace BarChip.Share.Uc;

/// <summary>将绑定的图标键转为动态资源引用，主题切换后无需重新触发业务数据绑定。</summary>
public static class ImageResource
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
        "Key", typeof(string), typeof(ImageResource), new PropertyMetadata(null, OnKeyChanged));

    public static string? GetKey(DependencyObject target) => (string?)target.GetValue(KeyProperty);
    public static void SetKey(DependencyObject target, string? value) => target.SetValue(KeyProperty, value);

    private static void OnKeyChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not Image image)
            return;
        if (args.NewValue is string key && !string.IsNullOrWhiteSpace(key))
            image.SetResourceReference(Image.SourceProperty, key);
        else
            image.ClearValue(Image.SourceProperty);
    }
}
