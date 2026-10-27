using Prism.Services.Dialogs;

namespace BarChip.View.Views
{
   /// <summary>
   /// DialogHostView.xaml 用于DialogService载体窗口
   /// </summary>
   public partial class DialogHostView :IDialogWindow
   {
      /// <summary>
      /// 初始化 DialogHostView 实例。
      /// </summary>
      public DialogHostView()
      {
         InitializeComponent();
      }

      /// <summary>
      /// 操作结果。
      /// </summary>
      public IDialogResult? Result { get; set; }
   }
}
