using BarChip.Common;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public partial class AboutUsViewModel : BindableBase, IDialogResultable<bool>
{
   /// <summary>
   /// 当前应用的软件信息。
   /// </summary>
   public AppInfo Info => AppInfo.Instance;

   /// <summary>
   /// 操作结果。
   /// </summary>
   public bool Result { get; set; }
   /// <summary>
   /// 关闭窗口的回调。
   /// </summary>
   public Action? CloseAction { get; set; }

   /// <summary>
   /// 确认并关闭对话框。
   /// </summary>
   [RelayCommand]
   private void Sure()
   {
      Result = true;
      CloseAction?.Invoke();
   }

   /// <summary>
   /// 关闭对话框。
   /// </summary>
   [RelayCommand]
   private void Cancel()
   {
      CloseAction?.Invoke();
   }
}
