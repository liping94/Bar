using System.Collections.ObjectModel;
using System.ComponentModel;
using BarChip.View.Models;
using BarChip.View.Services;
using BarChip.View.Views;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Data;
using HandyControl.Tools.Extension;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

public partial class HardwareViewModel(HardwareService hardware) : BindableBase
{
   private bool _initialized;
   private bool _deletePromptOpen;
   public ObservableCollection<HardwareItemViewModel> Devices { get; } = new();
   public ObservableCollection<string> SerialPorts { get; } = new();
   public static IReadOnlyList<int> BaudRates { get; } = new[] { 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200 };
   public static IReadOnlyList<short> DataBits { get; } = new short[] { 5, 6, 7, 8 };
   public static IReadOnlyList<HardwareChoice<string>> Parities { get; } = new[]
   {
      new HardwareChoice<string>("None", "无校验"), new("Odd", "奇校验"), new("Even", "偶校验")
   };
   public static IReadOnlyList<HardwareChoice<string>> StopBits { get; } = new[]
   {
      new HardwareChoice<string>("One", "1"), new("Two", "2")
   };
   public static IReadOnlyList<HardwareChoice<string>> FlowControls { get; } = new[]
   {
      new HardwareChoice<string>("None", "无"), new("RtsCts", "RTS / CTS"), new("XOnXOff", "XON / XOFF")
   };
   public static IReadOnlyList<HardwareChoice<HardwareKind>> HardwareKinds { get; } = new[]
   {
      new HardwareChoice<HardwareKind>(HardwareKind.SourceMeter, "源表"), new(HardwareKind.Spectrometer, "光谱仪"),
      new(HardwareKind.MotionController, "运动控制")
   };

   public HardwareItemViewModel? CurrentDevice
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         Message = "";
         RaisePropertyChanged(nameof(HasSelection));
         NotifyCommands();
      }
   }
   public bool IsBusy
   {
      get;
      private set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(CanEditPage));
         NotifyCommands();
      }
   }
   public bool CanEditPage => !IsBusy;
   public string Message
   {
      get;
      private set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(HasMessage)); }
   } = "";
   public bool IsError { get; private set => SetProperty(ref field, value); }
   public bool HasMessage => Message.Length > 0;
   public bool HasSelection => CurrentDevice is not null;
   public string DeviceSummary => $"{Devices.Count(item => item.Runtime.Status == HardwareConnectionStatus.Connected)} / {Devices.Count} 台设备已连接";
   private bool CanAdd => _initialized && !IsBusy;
   private bool CanSave => CanAdd && CurrentDevice is { IsDirty: true, CanEdit: true };
   private bool CanRevert => CanSave && CurrentDevice!.HasSavedConfiguration;
   private bool CanDelete => CanAdd && !_deletePromptOpen && CurrentDevice is { CanEdit: true };
   private bool CanConnect => CanAdd && CurrentDevice is not null && !CurrentDevice.Runtime.IsCancelling
      && !CurrentDevice.Runtime.IsInUse
      && CurrentDevice.Runtime.Status != HardwareConnectionStatus.Disconnecting;

   [RelayCommand]
   private async Task LoadedAsync()
   {
      try
      {
         await hardware.InitializeAsync();
         if (!_initialized)
         {
            foreach (var info in hardware.Devices) Attach(new HardwareItemViewModel(info, hardware.GetRuntime(info.Id)));
            _initialized = true;
            CurrentDevice = Devices.FirstOrDefault();
            RefreshPorts();
         }
         NotifyCommands();
      }
      catch (Exception ex) { ShowMessage($"加载硬件配置失败：{ex.Message}", true); }
   }

   [RelayCommand(CanExecute = nameof(CanAdd))]
   private async Task AddDeviceAsync()
   {
      var info = await Dialog.Show<HardwareInfoView>(token: "HomePage")
         .Initialize<HardwareInfoViewModel>(vm => vm.Result = new HardwareCreationInfo
         {
            Name = $"设备 {Devices.Count + 1}", Kind = HardwareKind.SourceMeter
         }).GetResultAsync<HardwareCreationInfo?>();
      if (info is not null) AddDevice(info.Kind, info.Name);
   }

   internal HardwareItemViewModel AddDevice(HardwareKind kind, string name)
   {
      var info = new HardwareInfo
      {
         Kind = kind, Name = name.Trim(),
         ConnectionMode = kind == HardwareKind.Spectrometer ? HardwareConnectionMode.Gpib : HardwareConnectionMode.Lan,
         Model = kind == HardwareKind.MotionController ? "TCP 运动控制" : "",
         Lan = kind == HardwareKind.MotionController ? new() { IpAddress = "127.0.0.1", Port = "5000" } : new()
      };
      var item = new HardwareItemViewModel(info, hardware.GetRuntime(info.Id), isNew: true);
      Attach(item);
      CurrentDevice = item;
      return item;
   }

   private void Attach(HardwareItemViewModel item)
   {
      Devices.Add(item);
      item.PropertyChanged += OnItemChanged;
      RaisePropertyChanged(nameof(DeviceSummary));
   }

   [RelayCommand(CanExecute = nameof(CanSave))]
   private async Task SaveAsync()
   {
      if (CurrentDevice is { } item) await SaveDeviceAsync(item);
   }

   internal async Task<bool> SaveDeviceAsync(HardwareItemViewModel item)
   {
      if (IsBusy || !item.CanEdit) return false;
      var error = item.Draft.Validate();
      if (error.Length > 0) { ShowMessage(error, true); return false; }
      IsBusy = true;
      try
      {
         if (!await hardware.SaveAsync(item.Draft))
         {
            ShowMessage("保存失败，请检查文件写入。修改仍保留在当前草稿中。", true);
            return false;
         }
         item.MarkSaved(hardware.Devices.Single(info => info.Id == item.Id));
         ShowMessage("配置已保存。", false);
         return true;
      }
      catch (Exception ex) { ShowMessage($"保存失败：{ex.Message}", true); return false; }
      finally { IsBusy = false; }
   }

   [RelayCommand(CanExecute = nameof(CanRevert))]
   private void Revert()
   {
      CurrentDevice?.Revert();
      ShowMessage("已撤销当前设备的修改。", false);
   }

   [RelayCommand(CanExecute = nameof(CanDelete))]
   private void Delete()
   {
      var item = CurrentDevice;
      if (item is null) return;
      _deletePromptOpen = true;
      NotifyCommands();
      Growl.Ask(new GrowlInfo
      {
         Message = $"确认删除 [{item.Draft.Name}] 的硬件配置？",
         ConfirmStr = "删除", CancelStr = "取消", Token = "HomePage",
         ActionBeforeClose = confirmed =>
         {
            _deletePromptOpen = false;
            if (confirmed) _ = RemoveDeviceAsync(item);
            NotifyCommands();
            return true;
         }
      });
   }

   internal async Task RemoveDeviceAsync(HardwareItemViewModel item)
   {
      if (IsBusy || !item.CanEdit || !Devices.Contains(item)) return;
      IsBusy = true;
      try
      {
         if (!await hardware.DeleteAsync(item.Id))
         {
            ShowMessage("删除保存失败，设备配置已保留。", true);
            return;
         }
         var index = Devices.IndexOf(item);
         item.PropertyChanged -= OnItemChanged;
         item.Dispose();
         Devices.Remove(item);
         if (ReferenceEquals(CurrentDevice, item))
            CurrentDevice = Devices.Count == 0 ? null : Devices[Math.Min(index, Devices.Count - 1)];
         RaisePropertyChanged(nameof(DeviceSummary));
      }
      catch (Exception ex) { ShowMessage($"删除失败：{ex.Message}", true); }
      finally { IsBusy = false; }
   }

   [RelayCommand(CanExecute = nameof(CanConnect), AllowConcurrentExecutions = true)]
   private async Task ToggleConnectionAsync()
   {
      var item = CurrentDevice;
      if (item is null) return;
      try
      {
         if (item.Runtime.Status == HardwareConnectionStatus.Connecting)
         {
            hardware.CancelConnection(item.Id);
            return;
         }
         if (item.Runtime.Status is HardwareConnectionStatus.Connected or HardwareConnectionStatus.Reconnecting)
         {
            await hardware.DisconnectAsync(item.Id);
            return;
         }
         if (item.IsDirty && !await SaveDeviceAsync(item)) return;
         await hardware.ConnectAsync(item.Id);
      }
      catch (Exception ex) { ShowMessage($"连接操作失败：{ex.Message}", true); }
   }

   [RelayCommand]
   private void RefreshPorts()
   {
      try
      {
         var ports = HardwareService.GetSerialPorts();
         SerialPorts.Clear();
         foreach (var port in ports) SerialPorts.Add(port);
      }
      catch (Exception ex) { ShowMessage($"无法枚举串口，可手动输入串口号。{ex.Message}", true); }
   }

   private void OnItemChanged(object? sender, PropertyChangedEventArgs args)
   {
      RaisePropertyChanged(nameof(DeviceSummary));
      NotifyCommands();
   }
   private void ShowMessage(string message, bool isError) { IsError = isError; Message = message; }
   private void NotifyCommands()
   {
      AddDeviceCommand.NotifyCanExecuteChanged();
      SaveCommand.NotifyCanExecuteChanged();
      RevertCommand.NotifyCanExecuteChanged();
      DeleteCommand.NotifyCanExecuteChanged();
      ToggleConnectionCommand.NotifyCanExecuteChanged();
   }
}
