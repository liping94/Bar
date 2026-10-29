using BarChip.View.Models;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public class HardwareCreationInfo : BindableBase
{
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name { get; set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 种类。
   /// </summary>
   public HardwareKind Kind { get; set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(IsSourceMeter)); } }
   /// <summary>
   /// 是否源表接口。
   /// </summary>
   public bool IsSourceMeter => Kind == HardwareKind.SourceMeter;
   /// <summary>
   /// 当前选中的型号或编辑模型。
   /// </summary>
   public Instrument.Metadata.InstrumentModelDescriptor? SelectedModel { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 可选择的源设备型号。
   /// </summary>
   public IReadOnlyList<Instrument.Metadata.InstrumentModelDescriptor> SourceModels => Instrument.Metadata.InstrumentModelCatalog.BuiltIn.Models;
}

public partial class HardwareInfoViewModel : BindableBase, IDialogResultable<HardwareCreationInfo?>
{
   /// <summary>
   /// 操作结果。
   /// </summary>
   public HardwareCreationInfo? Result { get; set => SetProperty(ref field, value); } = new();
   /// <summary>
   /// 错误说明。
   /// </summary>
   public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 关闭窗口的回调。
   /// </summary>
   public Action? CloseAction { get; set; }
   /// <summary>
   /// 取消设备编辑并关闭对话框。
   /// </summary>
   [RelayCommand]
   private void Close() { Result = null; CloseAction?.Invoke(); }
   /// <summary>
   /// 确认当前输入并关闭对话框。
   /// </summary>
   [RelayCommand]
   private void Sure()
   {
      if (string.IsNullOrWhiteSpace(Result?.Name)) { ErrorMessage = BarChip.Language.LangService.Instance.GetValue("UiEnterADeviceName"); return; }
      if (Result.IsSourceMeter && Result.SelectedModel is null) { ErrorMessage = BarChip.Language.LangService.Instance.GetValue("UiSelectASourceMeterModel"); return; }
      Result.Name = Result.Name.Trim();
      CloseAction?.Invoke();
   }
}
