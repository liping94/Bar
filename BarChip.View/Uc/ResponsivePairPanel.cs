using System.Windows;
using System.Windows.Controls;

namespace BarChip.View.Uc;

/// <summary>宽窗口按比例排列两个子区，窄窗口在同一列依次排列。</summary>
public sealed class ResponsivePairPanel : Panel
{
    public static readonly DependencyProperty StackBelowProperty = DependencyProperty.Register(nameof(StackBelow),
        typeof(double), typeof(ResponsivePairPanel), new FrameworkPropertyMetadata(800d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty LeftShareProperty = DependencyProperty.Register(nameof(LeftShare),
        typeof(double), typeof(ResponsivePairPanel), new FrameworkPropertyMetadata(.5d, FrameworkPropertyMetadataOptions.AffectsMeasure),
        value => value is double share && share is > 0 and < 1);
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap),
        typeof(double), typeof(ResponsivePairPanel), new FrameworkPropertyMetadata(12d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty AnchorLastProperty = DependencyProperty.Register(nameof(AnchorLast),
        typeof(bool), typeof(ResponsivePairPanel), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsArrange));
    public static readonly DependencyProperty ViewportHeightProperty = DependencyProperty.Register(nameof(ViewportHeight),
        typeof(double), typeof(ResponsivePairPanel), new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double StackBelow { get => (double)GetValue(StackBelowProperty); set => SetValue(StackBelowProperty, value); }
    public double LeftShare { get => (double)GetValue(LeftShareProperty); set => SetValue(LeftShareProperty, value); }
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }
    public bool AnchorLast { get => (bool)GetValue(AnchorLastProperty); set => SetValue(AnchorLastProperty, value); }
    public double ViewportHeight { get => (double)GetValue(ViewportHeightProperty); set => SetValue(ViewportHeightProperty, value); }

    protected override Size MeasureOverride(Size available)
    {
        var stacked = available.Width < StackBelow || double.IsInfinity(available.Width) || InternalChildren.Count != 2;
        var width = Math.Max(0, available.Width - Gap);
        if (double.IsFinite(ViewportHeight) && InternalChildren.Count == 2)
        {
            var left = InternalChildren[0];
            var right = InternalChildren[1];
            left.Measure(new Size(stacked ? available.Width : width * LeftShare, double.PositiveInfinity));

            // 外层负责在窗口较矮时滚动，右侧表格仍以有限高度度量并保留行虚拟化。
            var height = stacked ? ViewportHeight : Math.Max(ViewportHeight, left.DesiredSize.Height);
            right.Measure(new Size(stacked ? available.Width : width * (1 - LeftShare), height));
            return stacked
                ? new Size(Math.Max(left.DesiredSize.Width, right.DesiredSize.Width), left.DesiredSize.Height + Gap + right.DesiredSize.Height)
                : new Size(available.Width, Math.Max(height, right.DesiredSize.Height));
        }
        var desired = new Size();
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            child.Measure(new Size(stacked ? available.Width : width * (i == 0 ? LeftShare : 1 - LeftShare), double.PositiveInfinity));
            var measured = child.DesiredSize;
            desired = stacked
                ? new Size(Math.Max(desired.Width, measured.Width), desired.Height + measured.Height + (i == 0 ? 0 : Gap))
                : new Size(desired.Width + measured.Width + (i == 0 ? 0 : Gap), Math.Max(desired.Height, measured.Height));
        }
        return desired;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (finalSize.Width < StackBelow || InternalChildren.Count != 2)
        {
            var y = 0d;
            for (var i = 0; i < InternalChildren.Count; i++)
            {
                var child = InternalChildren[i];
                // 内容不足一屏时，最后一组贴在可视区底部。
                if (AnchorLast && i == InternalChildren.Count - 1)
                    y = Math.Max(y, finalSize.Height - child.DesiredSize.Height);
                child.Arrange(new Rect(0, y, finalSize.Width, child.DesiredSize.Height));
                y += child.DesiredSize.Height + Gap;
            }
        }
        else
        {
            var width = Math.Max(0, finalSize.Width - Gap);
            var first = width * LeftShare;
            InternalChildren[0].Arrange(new Rect(0, 0, first, finalSize.Height));
            InternalChildren[1].Arrange(new Rect(first + Gap, 0, width - first, finalSize.Height));
        }
        return finalSize;
    }
}
