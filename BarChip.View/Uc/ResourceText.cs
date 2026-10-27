using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Uc;

/// <summary>
/// 按绑定的资源键显示文字，并响应语言资源切换。
/// </summary>
public static class ResourceText
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
        "Key", typeof(string), typeof(ResourceText), new PropertyMetadata(null, KeyChanged));
    /// <summary>
    /// 获取用于查找或绑定的键。
    /// </summary>
    /// <param name="element">目标界面元素。</param>
    /// <returns>用于查找或绑定的键。</returns>
    public static string? GetKey(DependencyObject element) => (string?)element.GetValue(KeyProperty);
    /// <summary>
    /// 设置用于查找或绑定的键。
    /// </summary>
    /// <param name="element">目标界面元素。</param>
    /// <param name="value">待处理的值。</param>
    public static void SetKey(DependencyObject element, string? value) => element.SetValue(KeyProperty, value);
    /// <summary>
    /// 在用于查找或绑定的键变化后更新关联状态。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private static void KeyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not TextBlock text) return;
        if (e.NewValue is string { Length: > 0 } key) text.SetResourceReference(TextBlock.TextProperty, key);
        else text.SetValue(TextBlock.TextProperty, "");
    }
}
