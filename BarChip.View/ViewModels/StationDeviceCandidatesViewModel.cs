using System.Collections.ObjectModel;
using System.Windows.Data;
using System.Windows.Input;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

/// <summary>在同一设备目录上为每个选择入口保留独立的搜索条件。</summary>
public sealed class StationDeviceCandidatesViewModel : BindableBase, IDisposable
{
   private string _keyword = "";

   internal StationDeviceCandidatesViewModel(ObservableCollection<HardwareReferenceViewModel> candidates, ICommand selectCommand)
   {
      SelectCommand = selectCommand;
      Devices = new ListCollectionView(candidates) { Filter = Matches };
      Devices.LiveFilteringProperties.Add(nameof(HardwareReferenceViewModel.Name));
      Devices.LiveFilteringProperties.Add(nameof(HardwareReferenceViewModel.Model));
      Devices.LiveFilteringProperties.Add(nameof(HardwareReferenceViewModel.Endpoint));
      Devices.IsLiveFiltering = true;
   }

   public ListCollectionView Devices { get; }
   public ICommand SelectCommand { get; }

   public string SearchText
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         _keyword = value.Trim();
         Devices.Refresh();
      }
   } = "";

   private bool Matches(object item) => item is HardwareReferenceViewModel device
      && (_keyword.Length == 0
         || device.Name.Contains(_keyword, StringComparison.CurrentCultureIgnoreCase)
         || device.Model.Contains(_keyword, StringComparison.CurrentCultureIgnoreCase)
         || device.Endpoint.Contains(_keyword, StringComparison.CurrentCultureIgnoreCase));

   public void Dispose() => Devices.DetachFromSourceCollection();
}
