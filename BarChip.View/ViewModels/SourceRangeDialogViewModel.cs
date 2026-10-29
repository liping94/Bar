using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Instrument.Models;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public sealed partial class SourceRangeDialogViewModel : BarChip.Share.Localization.LocalizedBindableBase, IDialogResultable<bool>
{
    private SourceRangeRole _role;
    private string? _modelId;
    /// <summary>
    /// 编辑器。
    /// </summary>
    public SourceMeterRangesViewModel? Editor { get; private set; }
    /// <summary>
    /// 操作结果。
    /// </summary>
    public bool Result { get; set; }
    /// <summary>
    /// 关闭窗口的回调。
    /// </summary>
    public Action? CloseAction { get; set; }
    /// <summary>
    /// 是否处于复制模式。
    /// </summary>
    public bool IsCopy { get; private set; }
    /// <summary>
    /// 是否处于新增模式。
    /// </summary>
    public bool IsAdd => !IsCopy;
    /// <summary>
    /// 是否从型号能力目录选择档位。
    /// </summary>
    public bool UseDefinition
    {
        get; set
        {
            if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(IsManual));
        }
    }
    /// <summary>
    /// 是否使用手动输入。
    /// </summary>
    public bool IsManual => !UseDefinition;
    /// <summary>
    /// 标题。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string Title => IsCopy ? BarChip.Language.LangService.Instance.GetValue("UiCopyRanges") : BarChip.Language.LangService.Instance.Format("UiAdd0", SourceRangeRoles.Get(_role).Title);
    /// <summary>
    /// 确认操作的回调文本。
    /// </summary>
    [BarChip.Language.LocalizedProperty] public string ConfirmText => IsCopy ? BarChip.Language.LangService.Instance.GetValue("CsvTemplateDuplicate") : BarChip.Language.LangService.Instance.GetValue("UiAdd");
    /// <summary>
    /// 错误信息。
    /// </summary>
    public string Error { get; private set => SetProperty(ref field, value); } = "";

    /// <summary>
    /// 初始化当前对象的编辑或运行状态。
    /// </summary>
    /// <param name="editor">编辑器。</param>
    /// <param name="copy">是否复制当前配置。</param>
    public void Initialize(SourceMeterRangesViewModel editor, bool copy)
    {
        Editor = editor; IsCopy = copy; _role = editor.SelectedRole.Role; _modelId = editor.ModelId;
        editor.ResetInput(); UseDefinition = false; Error = ""; Result = false;
        RaisePropertyChanged("");
    }

    /// <summary>
    /// 确认当前编辑内容。
    /// </summary>
    [RelayCommand]
    private void Confirm()
    {
        if (Editor is null || !Editor.CanEdit) { Error = BarChip.Language.LangService.Instance.GetValue("UiDeviceCannotBeEditedNow"); return; }
        if (Editor.SelectedRole.Role != _role || Editor.ModelId != _modelId)
        { Error = BarChip.Language.LangService.Instance.GetValue("UiConfigurationChangedReopenToContinue"); return; }
        var count = Editor.Rows.Count;
        if (IsCopy) Editor.CopyCommand.Execute(null);
        else if (UseDefinition) Editor.AddDefinitionCommand.Execute(null);
        else Editor.AddManualCommand.Execute(null);
        if (Editor.Rows.Count == count) { Error = Editor.Message; return; }
        Result = true;
        CloseAction?.Invoke();
    }

    /// <summary>
    /// 取消档位选择并关闭对话框。
    /// </summary>
    [RelayCommand]
    private void Close() { Result = false; CloseAction?.Invoke(); }
}
