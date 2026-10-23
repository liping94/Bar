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
            foreach (var mode in new[] { ThemeMode.Dark, ThemeMode.Light })
            {
                Complete(() => theme.SetThemeAsync(mode), view);
                foreach (var text in new[] { "6", "", "not-a-number-not-a-number-not-a-number", "3" })
                {
                    input.SetCurrentValue(TextBox.TextProperty, text); Layout(view);
                    Assert(parameter.Value == text, "属性输入未通过原绑定写回。");
                    if (text == "3")
                    {
                        Assert(!Validation.GetHasError(input) && Validation.GetErrors(input).Count == 0,
                            "修正数值后校验状态或错误提示未消失。");
                        continue;
                    }
                    AssertDefaultInputStyle(input);
                    Assert(Validation.GetHasError(input) && Validation.GetErrorTemplate(input) is not null,
                        "未使用默认输入框的校验反馈。");
                    Assert(Validation.GetErrors(input).Single().ErrorContent?.ToString() == parameter.Error,
                        "默认校验提示丢失了参数错误信息。");
                    Assert(!Descendants<TextBlock>(view).Any(t => t.Name == "ParameterError"),
                        "仍额外绘制自定义参数错误文字。");
                    if (text == "6") OperationPreview(view, $"flow-value-error-{mode.ToString().ToLowerInvariant()}.png");
                }
            }
            Complete(() => theme.SetThemeAsync(ThemeMode.Dark), view);
        });
    }
}
