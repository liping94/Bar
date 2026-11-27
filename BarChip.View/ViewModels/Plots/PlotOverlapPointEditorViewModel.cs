using BarChip.View.Models;
using BarChip.View.Models.Plots;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BarChip.View.ViewModels.Plots;

public sealed class PlotOverlapPointEditorViewModel : ObservableObject
{
    private static readonly PlotOverlapPointStyle DefaultStyle = new();
    private readonly Action<PlotOverlapPointEditorViewModel, PlotOverlapPointStyle> _apply;
    private PlotOverlapPointStyle _style = DefaultStyle;
    private double _defaultWidth;

    internal PlotOverlapPointEditorViewModel(Guid id, int position, string name,
        Action<PlotOverlapPointEditorViewModel, PlotOverlapPointStyle> apply)
    {
        Id = id;
        Position = position;
        Name = name;
        _apply = apply;
    }

    public Guid Id { get; }
    public int Position { get; }
    public string Name { get; }
    public string Color { get; private set => SetProperty(ref field, value); } = "";
    public bool HasCustomColor => _style.Color is not null;
    public bool HasOverrides => _style != DefaultStyle;

    public static IReadOnlyList<PlotChoice<PlotLineStyle?>> LineStyles { get; } =
        [new(null, Language.LangService.Instance.GetValue("UiOverlapFollowSeries")),
         .. CurvilinearViewModel.LineStyles.Select(option => new PlotChoice<PlotLineStyle?>(option.Value, option.Name))];

    public bool IsVisible
    {
        get => _style.IsVisible;
        set => _apply(this, _style with { IsVisible = value });
    }

    public PlotChoice<PlotLineStyle?> LineStyle
    {
        get => LineStyles.First(option => option.Value == _style.LineStyle);
        set
        {
            if (value is not null) _apply(this, _style with { LineStyle = value.Value });
        }
    }

    public bool HasCustomLineWidth
    {
        get => _style.LineWidth.HasValue;
        set => _apply(this, _style with { LineWidth = value ? LineWidth : null });
    }

    public double LineWidth
    {
        get => _style.LineWidth ?? _defaultWidth;
        set
        {
            if (HasCustomLineWidth && value is >= .5 and <= 8) _apply(this, _style with { LineWidth = value });
        }
    }

    internal void Refresh(PlotOverlapPointStyle style, double defaultWidth)
    {
        var previous = _style;
        var previousWidth = LineWidth;
        _style = style;
        _defaultWidth = defaultWidth;

        if (previous.Color != style.Color || Color.Length == 0)
        {
            var color = PlotOverlapColors.Resolve(Position, style.Color);
            Color = $"#{color.Red:X2}{color.Green:X2}{color.Blue:X2}";
            OnPropertyChanged(nameof(HasCustomColor));
        }
        if (previous.IsVisible != style.IsVisible) OnPropertyChanged(nameof(IsVisible));
        if (previous.LineStyle != style.LineStyle) OnPropertyChanged(nameof(LineStyle));
        if (previous.LineWidth.HasValue != style.LineWidth.HasValue) OnPropertyChanged(nameof(HasCustomLineWidth));
        if (previousWidth != LineWidth) OnPropertyChanged(nameof(LineWidth));
        if ((previous == DefaultStyle) != (style == DefaultStyle)) OnPropertyChanged(nameof(HasOverrides));
    }
}
