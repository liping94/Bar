using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;

namespace BarChip.View.ViewModels;

public sealed class FlowScriptEditorViewModel(string title) : IDialogResultable<string?>
{
    public string Title { get; } = title;
    public string? Result { get; set; }
    public Action? CloseAction { get; set; }
    public IRelayCommand CancelCommand => new RelayCommand(() => { Result = null; CloseAction?.Invoke(); });
}
