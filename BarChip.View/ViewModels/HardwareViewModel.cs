using BarChip.View.Services.Devices;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO.Ports;
using BarChip.PermissionControl;
using BarChip.Share.Services;
using BarChip.View.Models;
using BarChip.View.Views;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using HandyControl.Tools.Extension;

namespace BarChip.View.ViewModels;

/// <summary>
/// 初始化 HardwareViewModel 实例。
/// </summary>
/// <param name="hardware">硬件访问服务。</param>
/// <param name="notifications">消息提示服务。</param>
public partial class HardwareViewModel(HardwareService hardware, INotificationService notifications) : Share.Localization.LocalizedBindableBase
{
   private bool _initialized;
   private bool _permissionSubscribed;
   private bool _deletePromptOpen;
   /// <summary>
   /// 设备集合。
   /// </summary>
   public ObservableCollection<HardwareItemViewModel> Devices { get; } = new();
   /// <summary>
   /// 可用串口列表。
   /// </summary>
   public ObservableCollection<string> SerialPorts { get; } = new();
   /// <summary>
   /// 可用 USB-TMC VISA 资源列表。
   /// </summary>
   public ObservableCollection<string> UsbVisaResources { get; } = new();
   /// <summary>
   /// 可选串口波特率。
   /// </summary>
   public static IReadOnlyList<int> BaudRates { get; } = new[] { 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200 };
   /// <summary>
   /// 串口数据位数。
   /// </summary>
   public static IReadOnlyList<int> DataBits { get; } = new[] { 5, 6, 7, 8 };
   /// <summary>
   /// 可选串口校验方式。
   /// </summary>
   public static IReadOnlyList<HardwareChoice<Parity>> Parities { get; } = new[]
   {
      new HardwareChoice<Parity>(Parity.None, Language.LangService.Instance.GetValue("UiNoParity")), new(Parity.Odd, Language.LangService.Instance.GetValue("UiOddParity")), new(Parity.Even, Language.LangService.Instance.GetValue("UiEvenParity")),
      new(Parity.Mark, Language.LangService.Instance.GetValue("UiMarkParity")), new(Parity.Space, Language.LangService.Instance.GetValue("UiSpaceParity"))
   };
   /// <summary>
   /// 串口停止位。
   /// </summary>
   public static IReadOnlyList<HardwareChoice<StopBits>> StopBits { get; } = new[]
   {
      new HardwareChoice<StopBits>(System.IO.Ports.StopBits.One, "1"), new(System.IO.Ports.StopBits.OnePointFive, "1.5"), new(System.IO.Ports.StopBits.Two, "2")
   };
   /// <summary>
   /// 可选流程控制方式。
   /// </summary>
   public static IReadOnlyList<HardwareChoice<Handshake>> Handshakes { get; } = new[]
   {
      new HardwareChoice<Handshake>(Handshake.None, Language.LangService.Instance.GetValue("UiNone")), new(Handshake.RequestToSend, "RTS / CTS"),
      new(Handshake.XOnXOff, "XON / XOFF"), new(Handshake.RequestToSendXOnXOff, "RTS / CTS + XON / XOFF")
   };
   /// <summary>
   /// 可选硬件种类。
   /// </summary>
   public static IReadOnlyList<HardwareChoice<HardwareKind>> HardwareKinds => Enum.GetValues<HardwareKind>()
      .Select(kind => new HardwareChoice<HardwareKind>(kind, kind.Title())).ToArray();

   /// <summary>
   /// 当前设备配置。
   /// </summary>
   public HardwareItemViewModel? CurrentDevice
   {
      get;
      set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(HasSelection));
         NotifyCommands();
      }
   }
   /// <summary>
   /// 是否正在执行操作。
   /// </summary>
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
   /// <summary>
   /// 是否允许编辑当前页面。
   /// </summary>
   public bool CanEditPage => !IsBusy && PermissionSession.Current.CanAccess("System.Settings.Hardware");
   /// <summary>
   /// 是否具有当前选择。
   /// </summary>
   public bool HasSelection => CurrentDevice is not null;
   public bool InitializationFailed { get; private set => SetProperty(ref field, value); }
   /// <summary>
   /// 设备信息摘要。
   /// </summary>
   [Language.LocalizedProperty] public string DeviceSummary => Language.LangService.Instance.Format("Ui01DevicesConnected", Devices.Count(item => item.Runtime.Status == HardwareConnectionStatus.Connected), Devices.Count);
   /// <summary>
   /// 是否允许添加条目。
   /// </summary>
   private bool CanAdd => _initialized && !IsBusy && PermissionSession.Current.CanAccess("System.Settings.Hardware");
   /// <summary>
   /// 是否允许保存。
   /// </summary>
   private bool CanSave => CanAdd && CurrentDevice is { IsDirty: true, CanEdit: true };
   /// <summary>
   /// 是否允许恢复已保存配置。
   /// </summary>
   private bool CanRevert => CanSave && CurrentDevice!.HasSavedConfiguration;
   /// <summary>
   /// 是否允许删除。
   /// </summary>
   private bool CanDelete => CanAdd && !_deletePromptOpen && CurrentDevice is { CanEdit: true };
   /// <summary>
   /// 是否允许建立连接。
   /// </summary>
   private bool CanConnect => CanAdd && CurrentDevice is not null && !CurrentDevice.Runtime.IsCancelling
      && !CurrentDevice.Runtime.IsInUse
      && CurrentDevice.Runtime.Status != HardwareConnectionStatus.Disconnecting;

   /// <summary>
   /// 在页面加载后异步初始化内容。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand]
   private async Task LoadedAsync()
   {
      if (IsBusy) return;
      if (!_permissionSubscribed)
      {
         System.Windows.WeakEventManager<PermissionSession, EventArgs>.AddHandler(PermissionSession.Current, nameof(PermissionSession.Changed), AccessChanged);
         _permissionSubscribed = true;
      }
      IsBusy = true;
      InitializationFailed = false;
      try
      {
         await hardware.InitializeAsync();
         if (!_initialized)
         {
            foreach (var info in hardware.Devices) Attach(new HardwareItemViewModel(info, hardware.GetRuntime(info.Id), hardware: hardware));
            _initialized = true;
            CurrentDevice = Devices.FirstOrDefault();
            RefreshPorts();
            TryLoadUsbVisaResourcesSilently();
         }
         NotifyCommands();
      }
      catch (Exception ex)
      {
         InitializationFailed = true;
         Serilog.Log.Error(ex, "加载硬件配置失败");
         ShowMessage(Language.LangService.Instance.GetValue("UiFailedToLoadHardwareSettings"), true);
      }
      finally { IsBusy = false; }
   }

   /// <summary>
   /// 添加设备配置。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand(CanExecute = nameof(CanAdd))]
   private async Task AddDeviceAsync()
   {
      if (!CanAdd) return;
      var info = await Dialog.Show<HardwareInfoView>(token: "HomePage")
         .Initialize<HardwareInfoViewModel>(vm => vm.Result = new HardwareCreationViewModel
         {
            Name = Language.LangService.Instance.Format("UiDevice0", Devices.Count + 1), Kind = HardwareKind.SourceMeter
         }).GetResultAsync<HardwareCreationViewModel?>();
      if (info is not null && CanAdd)
      {
         var item = AddDevice(info.Kind, info.Name);
         if (info.SelectedModel is { } model) item.SelectedModel = model;
      }
   }

   /// <summary>
   /// 添加设备配置。
   /// </summary>
   /// <param name="kind">种类。</param>
   /// <param name="name">名称。</param>
   /// <returns>新建的设备编辑条目。</returns>
   internal HardwareItemViewModel AddDevice(HardwareKind kind, string name)
   {
      PermissionSession.Current.Demand("System.Settings.Hardware");
      var info = new HardwareInfo
      {
         Kind = kind, Name = name.Trim(),
         ConnectionMode = kind == HardwareKind.Spectrometer ? HardwareConnectionMode.Gpib : HardwareConnectionMode.Lan,
         Model = kind == HardwareKind.MotionController ? Language.LangService.Instance.GetValue("UiTCPMotionControl") : "",
         Lan = kind == HardwareKind.MotionController ? new() { IpAddress = "127.0.0.1", Port = "5000" } : new()
      };
      var item = new HardwareItemViewModel(info, hardware.GetRuntime(info.Id), isNew: true, hardware: hardware);
      Attach(item);
      CurrentDevice = item;
      return item;
   }

   /// <summary>
   /// 订阅设备条目的编辑与运行状态变化。
   /// </summary>
   /// <param name="item">当前条目。</param>
   private void Attach(HardwareItemViewModel item)
   {
      Devices.Add(item);
      item.PropertyChanged += OnItemChanged;
      RaisePropertyChanged(nameof(DeviceSummary));
   }

   /// <summary>
   /// 异步保存当前编辑内容。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand(CanExecute = nameof(CanSave))]
   private async Task SaveAsync()
   {
      if (CurrentDevice is { } item) await SaveDeviceAsync(item);
   }

   /// <summary>
   /// 保存设备配置。
   /// </summary>
   /// <param name="item">当前条目。</param>
   /// <returns>保存设备配置是否成功。</returns>
   internal async Task<bool> SaveDeviceAsync(HardwareItemViewModel item)
   {
      if (!PermissionSession.Current.CanAccess("System.Settings.Hardware")) { ShowMessage(Language.LangService.Instance.GetValue("UiYourAccountCannotSaveHardwareSettings"), true); return false; }
      if (IsBusy || !item.CanEdit) return false;
      var error = item.Draft.Validate();
      if (error.Length > 0) { ShowMessage(error, true); return false; }
      IsBusy = true;
      try
      {
         if (!await hardware.SaveAsync(item.Draft))
         {
            ShowMessage(Language.LangService.Instance.GetValue("UiSaveFailedCheckFileAccessChangesAreRetainedIn2"), true);
            return false;
         }
         item.MarkSaved(hardware.Devices.Single(info => info.Id == item.Id));
         ShowMessage(Language.LangService.Instance.GetValue("UiConfigurationSaved"), false);
         return true;
      }
      catch (Exception ex) { ShowMessage(Language.LangService.Instance.Format("UiSaveFailed0", Language.LangService.Instance.TranslateMessage(ex.Message)), true); return false; }
      finally { IsBusy = false; }
   }

   /// <summary>
   /// 放弃当前修改并恢复已保存内容。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanRevert))]
   private void Revert()
   {
      CurrentDevice?.Revert();
      ShowMessage(Language.LangService.Instance.GetValue("UiRevertedChangesToTheCurrentDevice"), false);
   }

   /// <summary>
   /// 删除当前选中的条目。
   /// </summary>
   [RelayCommand(CanExecute = nameof(CanDelete))]
   private void Delete()
   {
      if (!CanDelete) return;
      var item = CurrentDevice;
      if (item is null) return;
      _deletePromptOpen = true;
      NotifyCommands();
      notifications.Confirm(
         Language.LangService.Instance.Format("UiDeleteHardwareConfiguration0", item.Draft.Name),
         confirmed =>
         {
            _deletePromptOpen = false;
            if (confirmed) _ = RemoveDeviceAsync(item);
            NotifyCommands();
         },
         Language.LangService.Instance.GetValue("CsvTemplateDelete"),
         Language.LangService.Instance.GetValue("DbCancel"));
   }

   /// <summary>
   /// 移除设备配置。
   /// </summary>
   /// <param name="item">当前条目。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   internal async Task RemoveDeviceAsync(HardwareItemViewModel item)
   {
      if (!PermissionSession.Current.CanAccess("System.Settings.Hardware")) { ShowMessage(Language.LangService.Instance.GetValue("UiYourAccountCannotDeleteHardwareSettings"), true); return; }
      if (IsBusy || !item.CanEdit || !Devices.Contains(item)) return;
      IsBusy = true;
      try
      {
         if (!await hardware.DeleteAsync(item.Id))
         {
            ShowMessage(Language.LangService.Instance.GetValue("UiCouldNotSaveTheDeletionDeviceSettingsAreRetained"), true);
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
      catch (Exception ex) { ShowMessage(Language.LangService.Instance.Format("UiDeleteFailed0", Language.LangService.Instance.TranslateMessage(ex.Message)), true); }
      finally { IsBusy = false; }
   }

   /// <summary>
   /// 切换通信连接。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   [RelayCommand(CanExecute = nameof(CanConnect), AllowConcurrentExecutions = true)]
   private async Task ToggleConnectionAsync()
   {
      if (!CanConnect) return;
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
            if (item.Runtime.Status == HardwareConnectionStatus.Failed) ShowMessage(item.Runtime.Message, true);
            return;
         }
         if (item.IsDirty && !await SaveDeviceAsync(item)) return;
         await hardware.ConnectAsync(item.Id);
         if (item.Runtime.Status == HardwareConnectionStatus.Failed) ShowMessage(item.Runtime.Message, true);
      }
      catch (Exception ex)
      {
         Serilog.Log.Warning(ex, "设备连接操作失败");
         ShowMessage(Language.LangService.Instance.GetValue("UiCommunicationSessionCouldNotBeEstablished"), true);
      }
   }

   /// <summary>
   /// 刷新连接端口集合。
   /// </summary>
   [RelayCommand]
   private void RefreshPorts()
   {
      try
      {
         var ports = HardwareService.GetSerialPorts();
         SerialPorts.Clear();
         foreach (var port in ports) SerialPorts.Add(port);
      }
      catch (Exception ex)
      {
         Serilog.Log.Warning(ex, "读取串口列表失败");
         ShowMessage(Language.LangService.Instance.GetValue("UiCannotListSerialPorts"), true);
      }
   }

   /// <summary>
   /// 刷新在线 USB-TMC VISA 设备资源列表。
   /// </summary>
   [RelayCommand]
   private void RefreshUsbVisaResources()
   {
      if (!HardwareService.TryGetUsbVisaResources(out var resources, out var error))
      {
         Serilog.Log.Warning(error, "读取 USB-TMC VISA 资源列表失败");
         ShowMessage(Language.LangService.Instance.GetValue("UiCommunicationDriverUnavailableCheckTheVISARuntime"), true);
         return;
      }
      UsbVisaResources.Clear();
      foreach (var resource in resources) UsbVisaResources.Add(resource);
   }

   private void TryLoadUsbVisaResourcesSilently()
   {
      if (!HardwareService.TryGetUsbVisaResources(out var resources, out _)) return;
      UsbVisaResources.Clear();
      foreach (var resource in resources) UsbVisaResources.Add(resource);
   }

   /// <summary>
   /// 在当前条目变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
   private void OnItemChanged(object? sender, PropertyChangedEventArgs args)
   {
      RaisePropertyChanged(nameof(DeviceSummary));
      NotifyCommands();
   }
   /// <summary>
   /// 向用户显示当前操作结果。
   /// </summary>
   /// <param name="message">提示或日志消息。</param>
   /// <param name="isError">是否为错误提示。</param>
   private void ShowMessage(string message, bool isError)
   {
      if (isError) notifications.Error(message, waitTime: 5);
      else notifications.Success(message, waitTime: 3);
   }
   /// <summary>
   /// 通知更新命令可执行状态。
   /// </summary>
   private void NotifyCommands()
   {
      AddDeviceCommand.NotifyCanExecuteChanged();
      SaveCommand.NotifyCanExecuteChanged();
      RevertCommand.NotifyCanExecuteChanged();
      DeleteCommand.NotifyCanExecuteChanged();
      ToggleConnectionCommand.NotifyCanExecuteChanged();
   }
   /// <summary>
   /// 在权限变化后刷新可见内容和命令状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void AccessChanged(object? sender, EventArgs e) { RaisePropertyChanged(nameof(CanEditPage)); NotifyCommands(); }
}
