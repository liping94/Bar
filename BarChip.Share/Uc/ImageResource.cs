using System.Windows;
using System.Windows.Controls;

namespace BarChip.Share.Uc;

/// <summary>
/// 将绑定的图标键转为动态资源引用，主题切换后无需重新触发业务数据绑定。
/// </summary>
public static class ImageResource
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
        "Key", typeof(string), typeof(ImageResource), new PropertyMetadata(null, OnKeyChanged));

    /// <summary>
    /// 获取用于查找或绑定的键。
    /// </summary>
    /// <param name="target">设置或读取图片资源键的界面对象。</param>
    /// <returns>用于查找或绑定的键。</returns>
    public static string? GetKey(DependencyObject target) => (string?)target.GetValue(KeyProperty);
    /// <summary>
    /// 设置用于查找或绑定的键。
    /// </summary>
    /// <param name="target">设置或读取图片资源键的界面对象。</param>
    /// <param name="value">待处理的值。</param>
    public static void SetKey(DependencyObject target, string? value) => target.SetValue(KeyProperty, value);

    /// <summary>
    /// 在用于查找或绑定的键变化后更新关联状态。
    /// </summary>
    /// <param name="target">设置或读取图片资源键的界面对象。</param>
    /// <param name="args">事件参数。</param>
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
