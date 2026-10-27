using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using BarChip.View.Uc;
using BarChip.View.ViewModels;

namespace BarChip.View.Views;

public partial class AccountDialogView : UserControl
{
    private AccountDialogViewModel? _model;

    /// <summary>
    /// 初始化 AccountDialogView 实例。
    /// </summary>
    public AccountDialogView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            ConnectModel();
            if (_model is not null)
                FocusField(_model.IsSwitch ? nameof(TargetAccount) : nameof(PasswordInput));
        };
        DataContextChanged += (_, _) => { if (IsLoaded) ConnectModel(); };
        Unloaded += (_, _) => DisconnectModel();
    }

    /// <summary>
    /// 订阅当前视图模型的变化通知。
    /// </summary>
    private void ConnectModel()
    {
        if (ReferenceEquals(_model, DataContext)) return;
        DisconnectModel();
        _model = DataContext as AccountDialogViewModel;
        if (_model is null) return;
        _model.FocusRequested += FocusField;
        _model.Activate();
    }

    /// <summary>
    /// 取消对当前视图模型的变化订阅。
    /// </summary>
    private void DisconnectModel()
    {
        if (_model is null) return;
        _model.FocusRequested -= FocusField;
        _model.Deactivate();
        _model.ClearSensitiveData();
        _model = null;
    }
    /// <summary>
    /// 将键盘焦点移到指定输入字段。
    /// </summary>
    /// <param name="name">名称。</param>
    private void FocusField(string name) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
    {
        if (FindName(name) is AccountPasswordBox field) field.FocusEditor();
        else if (FindName(name) is UIElement element) element.Focus();
    }));
    /// <summary>
    /// 处理控件的快捷键和键盘导航。
    /// </summary>
    /// <param name="sender">触发事件的对象。</param>
    /// <param name="e">事件参数。</param>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (TargetAccount.IsDropDownOpen) { TargetAccount.IsDropDownOpen = false; TargetAccount.Focus(); return; }
        if (DataContext is AccountDialogViewModel model && model.CloseCommand.CanExecute(null)) model.CloseCommand.Execute(null);
    }
}
