using BarChip.Language;
using BarChip.Share.Localization;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;

namespace BarChip.View.ViewModels;

public sealed partial class EaScanEditorDialogViewModel : LocalizedBindableBase, IDialogResultable<bool>
{
   private readonly string _titleKey;

   public EaScanEditorDialogViewModel(LivEaScanEditorViewModel editor, IReadOnlyList<SoaOption<bool>> eaModes, string titleKey)
   {
      Editor = editor;
      EaModes = eaModes;
      _titleKey = titleKey;
   }

   public LivEaScanEditorViewModel Editor { get; }
   public IReadOnlyList<SoaOption<bool>> EaModes { get; }
   public bool Result { get; set; }
   public Action? CloseAction { get; set; }

   [LocalizedProperty]
   public string Title => LangService.Instance.GetValue(_titleKey);

   [RelayCommand]
   private void Confirm()
   {
      if (!Editor.CanApply)
         return;
      Result = true;
      CloseAction?.Invoke();
   }

   [RelayCommand]
   private void Cancel() => CloseAction?.Invoke();
}
