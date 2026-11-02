using BarChip.View.Models;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public class HardwareCreationViewModel : BindableBase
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
