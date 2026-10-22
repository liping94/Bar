using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BarChip.View.Services;
using BarChip.View.ViewModels;
using BarChip.View.Views;

namespace BarChip.View.Tests;

internal static partial class Program
{
    private static void TestFlowParameterValidation()
    {
        FlowResources();
        WithParameterFile(path =>
        {
            var context = CreateContext();
            var theme = new ThemeService(path);
            var page = new FlowConfigurationViewModel(context, FlowServices(), theme);
            NavigatePage(page, context.Condition!.StationConditions[0].Id);
            var node = page.AddAction(page.Services.Catalog.Find("builtin.liv")!, new Point(350, 180))!;
            var parameter = node.Parameters.Single();
            var view = new FlowConfigurationView { DataContext = page };
            using var host = ThemeHost(view);
            PumpFlowTask(Task.Delay(260), view);
            var input = Descendants<TextBox>(view).Single(t => ReferenceEquals(t.DataContext, parameter)
                && BindingOperations.GetBinding(t, TextBox.TextProperty)?.Path.Path == "Value");
            var error = Descendants<TextBlock>(view).Single(t => t.Name == "ParameterError");
            var next = Descendants<TextBlock>(view).Single(t => t.Text == "执行方式");
            Rect Bounds(FrameworkElement element) => new(element.TranslatePoint(new Point(), view), element.RenderSize);
            foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
            {
                Complete(() => theme.SetThemeAsync(mode), view);
                foreach (var text in new[] { "6", "", "not-a-number-not-a-number-not-a-number", "3" })
                {
                    input.SetCurrentValue(TextBox.TextProperty, text); Layout(view);
                    Assert(parameter.Value == text, "属性输入未通过原绑定写回。");
                    if (text == "3")
                    {
                        Assert(!Validation.GetHasError(input) && error.Visibility == Visibility.Collapsed,
                            "修正数值后校验状态或错误提示未消失。");
                        continue;
                    }
                    Assert(Validation.GetHasError(input) && Validation.GetErrorTemplate(input) is null,
                        "校验被关闭或仍使用重复绘制错误文字的默认浮层。");
                    Assert(error.IsVisible && error.Text == parameter.Error
                        && Descendants<TextBlock>(view).Count(t => t.IsVisible && t.Text == parameter.Error) == 1,
                        "参数错误文字未显示一次。");
                    Assert(Bounds(error).Top >= Bounds(input).Bottom && Bounds(error).Bottom <= Bounds(next).Top,
                        "错误提示与输入框或下一个属性重叠。");
                    Assert(input.BorderBrush == view.FindResource("DangerBrush"), "输入框未保留错误红边。");
                    if (text == "6") OperationPreview(view, $"flow-value-error-{mode.ToString().ToLowerInvariant()}.png");
                }
            }
            Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view);
        });
    }
}
