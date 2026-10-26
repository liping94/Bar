using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using BarChip.View.Uc;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class AccountDialogView : UserControl
{
    public AccountDialogView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is not AccountDialogViewModel model) return;
            model.FocusRequested += FocusField;
            FocusField(model.IsSwitch ? nameof(TargetAccount) : nameof(PasswordInput));
        };
        Unloaded += (_, _) =>
        {
            if (DataContext is not AccountDialogViewModel model) return;
            model.FocusRequested -= FocusField;
            model.ClearSensitiveData();
        };
    }
    private void FocusField(string name) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
    {
        if (FindName(name) is AccountPasswordBox field) field.FocusEditor();
        else if (FindName(name) is UIElement element) element.Focus();
    }));
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (TargetAccount.IsDropDownOpen) { TargetAccount.IsDropDownOpen = false; TargetAccount.Focus(); return; }
        if (DataContext is AccountDialogViewModel model && model.CloseCommand.CanExecute(null)) model.CloseCommand.Execute(null);
    }
}
