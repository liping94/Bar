using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace BarChip.Share.Behaviors;

/// <summary>将 ViewModel 的字段错误字符串接入 WPF 验证模板。</summary>
public static class FieldValidation
{
    private const string ErrorTemplateKey = "InlineValidationErrorTemplate";
    private static readonly ConditionalWeakTable<FrameworkElement, ValidationState> States = new();

    public static readonly DependencyProperty ErrorTextProperty = DependencyProperty.RegisterAttached(
        "ErrorText",
        typeof(string),
        typeof(FieldValidation),
        new FrameworkPropertyMetadata(null, OnErrorTextChanged));

    public static void SetErrorText(DependencyObject element, string? value) => element.SetValue(ErrorTextProperty, value);

    public static string? GetErrorText(DependencyObject element) => (string?)element.GetValue(ErrorTextProperty);

    private static ValidationState GetState(FrameworkElement element) =>
        States.GetValue(element, static _ => new ValidationState());

    private static void OnErrorTextChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not FrameworkElement element)
            return;

        var state = GetState(element);
        state.ErrorText = args.NewValue as string;
        if (!state.HandlersAttached)
        {
            element.Loaded += OnLoaded;
            element.Unloaded += OnUnloaded;
            element.DataContextChanged += OnDataContextChanged;
            state.HandlersAttached = true;
        }

        ScheduleUpdate(element, state);
    }

    private static void OnLoaded(object sender, RoutedEventArgs args)
    {
        var element = (FrameworkElement)sender;
        ScheduleUpdate(element, GetState(element));
    }

    private static void OnUnloaded(object sender, RoutedEventArgs args)
    {
        var element = (FrameworkElement)sender;
        ClearValidation(element, GetState(element));
    }

    private static void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        var element = (FrameworkElement)sender;
        ScheduleUpdate(element, GetState(element));
    }

    private static void ScheduleUpdate(FrameworkElement element, ValidationState state)
    {
        if (!element.Dispatcher.HasShutdownStarted)
            element.Dispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(() => UpdateValidation(element, state)));
    }

    private static void UpdateValidation(FrameworkElement element, ValidationState state)
    {
        if (!element.IsLoaded || string.IsNullOrWhiteSpace(state.ErrorText))
        {
            ClearValidation(element, state);
            return;
        }

        var binding = BindingOperations.GetBindingExpressionBase(element, ErrorTextProperty);
        if (binding is null)
        {
            ClearValidation(element, state);
            return;
        }

        var existingError = state.ValidationError?.ErrorContent as string;
        if (ReferenceEquals(state.Binding, binding) && string.Equals(existingError, state.ErrorText, StringComparison.Ordinal))
            return;

        ClearValidation(element, state);

        if (element.TryFindResource(ErrorTemplateKey) is not ControlTemplate template)
            return;

        if (element.ReadLocalValue(Validation.ErrorTemplateProperty) == DependencyProperty.UnsetValue)
        {
            element.SetValue(Validation.ErrorTemplateProperty, template);
            state.AppliedTemplate = template;
        }

        // 错误挂在只读错误文本绑定上，避免改动输入控件自己的编辑绑定。
        var error = new ValidationError(ExternalErrorRule.Instance, binding, state.ErrorText, null!);
        Validation.MarkInvalid(binding, error);
        state.Binding = binding;
        state.ValidationError = error;
    }

    private static void ClearValidation(FrameworkElement element, ValidationState state)
    {
        if (state.Binding is not null && state.ValidationError is not null)
            Validation.ClearInvalid(state.Binding);

        state.Binding = null;
        state.ValidationError = null;

        if (state.AppliedTemplate is not null)
        {
            if (ReferenceEquals(element.ReadLocalValue(Validation.ErrorTemplateProperty), state.AppliedTemplate))
                element.ClearValue(Validation.ErrorTemplateProperty);

            state.AppliedTemplate = null;
        }
    }

    private sealed class ValidationState
    {
        public string? ErrorText { get; set; }
        public BindingExpressionBase? Binding { get; set; }
        public ValidationError? ValidationError { get; set; }
        public ControlTemplate? AppliedTemplate { get; set; }
        public bool HandlersAttached { get; set; }
    }

    private sealed class ExternalErrorRule : ValidationRule
    {
        public static ExternalErrorRule Instance { get; } = new();

        public override ValidationResult Validate(object value, CultureInfo cultureInfo) => ValidationResult.ValidResult;
    }
}
