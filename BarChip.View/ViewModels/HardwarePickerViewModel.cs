using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using BarChip.View.Models;
using BarChip.View.Services;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

/// <summary>按类型选择已保存硬件；刷新目录时保留选择，设备删除后保留失效引用。</summary>
public sealed class HardwarePickerViewModel : BindableBase, IDisposable
{
   private readonly HardwareService _hardware;
   private readonly HardwareKind _kind;
   private bool _refreshing;
   private HardwareReferenceViewModel _selected;

   public HardwarePickerViewModel(HardwareService hardware, HardwareKind kind)
   {
      _hardware = hardware;
      _kind = kind;
      _selected = new HardwareReferenceViewModel(null, kind);
      Choices = new() { _selected };
      CollectionChangedEventManager.AddHandler(hardware.Devices, OnDevicesChanged);
      Refresh(null);
   }

   public ObservableCollection<HardwareReferenceViewModel> Choices { get; private set => SetProperty(ref field, value); }
   public HardwareReferenceViewModel Selected
   {
      get => _selected;
      set
      {
         // ItemsSource 更换期间 ComboBox 会暂时回写 null，不能因此清掉工位的设备 ID。
         if (!_refreshing && value is not null && Choices.Contains(value))
            SetProperty(ref _selected, value);
      }
   }

   public void Select(Guid? id) => Refresh(id == Guid.Empty ? null : id);

   private void OnDevicesChanged(object? sender, NotifyCollectionChangedEventArgs args) => Refresh(Selected.Id);

   private void Refresh(Guid? selectedId)
   {
      _refreshing = true;
      try
      {
         var options = new List<HardwareReferenceViewModel> { Choices.First(option => option.Id is null) };
         foreach (var info in _hardware.Devices.Where(info => info.Kind == _kind))
         {
            var option = Choices.FirstOrDefault(item => item.Id == info.Id) ?? new HardwareReferenceViewModel(info.Id, _kind);
            option.Update(info, _hardware.GetRuntime(info.Id));
            options.Add(option);
         }
         var selected = options.FirstOrDefault(option => option.Id == selectedId);
         if (selected is null)
         {
            selected = Choices.FirstOrDefault(option => option.Id == selectedId) ?? new HardwareReferenceViewModel(selectedId, _kind);
            selected.Update(null, null);
            options.Add(selected);
         }
         Choices = new ObservableCollection<HardwareReferenceViewModel>(options);
         _selected = selected;
      }
      finally { _refreshing = false; }
      RaisePropertyChanged(nameof(Selected));
   }

   public void Dispose() => CollectionChangedEventManager.RemoveHandler(_hardware.Devices, OnDevicesChanged);
}
