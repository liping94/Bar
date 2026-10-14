using Prism.Services.Dialogs;

namespace BarChip.View.Views
{
   /// <summary>
   /// DialogHostView.xaml 用于DialogService载体窗口
   /// </summary>
   public partial class DialogHostView :IDialogWindow
   {
      public DialogHostView()
      {
         InitializeComponent();
      }

      public IDialogResult? Result { get; set; }
   }
}
