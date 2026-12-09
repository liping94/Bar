using System.Collections.ObjectModel;
using System.IO;
using BarChip.View.Models;
using FileOperation;
using BarChip.Hardware.Visa;
using Microsoft.Win32;
using Prism.Mvvm;
using BarChip.Hardware;
using BarChip.Hardware.Abstractions;
using System.Windows.Threading;
using TcpCommunication;
using BarChip.Hardware.Core.Interfaces;
using BarChip.Hardware.Core.Implements;

namespace BarChip.View.Services.Devices;

public interface IHardwareConnectionFactory
{
   /// <summary>
   /// 根据输入配置创建实例。
   /// </summary>
   /// <param name="configuration">配置信息。</param>
   /// <returns>仪器使用的通信连接。</returns>
   ICommunication Create(HardwareInfo configuration);
}

/// <summary>
/// 复用 Instrument 通信层；只建立通信会话，不在配置页执行测量或输出命令。
/// </summary>
public sealed class HardwareConnectionFactory : IHardwareConnectionFactory
{
   /// <summary>
   /// 根据输入配置创建实例。
   /// </summary>
   /// <param name="configuration">配置信息。</param>
   /// <returns>仪器使用的通信连接。</returns>
   public ICommunication Create(HardwareInfo configuration)
   {
      var error = configuration.Validate();
      if (error.Length > 0)
         throw new ArgumentException(error);
      if (configuration.Kind == HardwareKind.MotionController)
         throw new ArgumentException(Language.LangService.Instance.GetValue("UiMotionControlRequiresTheMotionClientFactory"));
      var timeout = int.Parse(configuration.Timeout);
      InstrumentOption options = configuration.ConnectionMode switch
      {
         HardwareConnectionMode.Lan => new LanOption
         {
            IpAddress = configuration.Lan.IpAddress.Trim(),
            Port = int.Parse(configuration.Lan.Port),
            Timeout = timeout,
            DeadSocketTerminationPort = GetDeadSocketTerminationPort(configuration)
         },
         HardwareConnectionMode.Serial => new SerialOption
         {
            PortName = configuration.Serial.PortName.Trim(), Timeout = timeout,
            BaudRate = configuration.Serial.BaudRate, DataBits = configuration.Serial.DataBits,
            Parity = configuration.Serial.Parity, StopBits = configuration.Serial.StopBits,
            Handshake = configuration.Serial.Handshake
         },
         HardwareConnectionMode.Gpib => new VisaOption
         {
            Timeout = timeout,
            ResourceName = $"GPIB{int.Parse(configuration.Gpib.Board)}::{int.Parse(configuration.Gpib.Address)}::INSTR"
         },
         HardwareConnectionMode.Vxi11 => new VisaOption
         {
            Timeout = timeout,
            ResourceName = $"TCPIP0::{configuration.Vxi.IpAddress.Trim()}::{configuration.Vxi.InstrumentName.Trim()}::INSTR"
         },
         HardwareConnectionMode.UsbTmc => VisaOption.FromResource(configuration.UsbTmc.ResourceName.Trim(), timeout),
         _ => throw new NotSupportedException(Language.LangService.Instance.GetValue("UiUnsupportedConnectionType"))
      };
      return CommunicationFactory.Create(options);
   }

   private static int? GetDeadSocketTerminationPort(HardwareInfo configuration)
   {
      if (configuration.Kind != HardwareKind.SourceMeter || !int.TryParse(configuration.Lan.Port, out var port)
          || port != Instrument.Implements.Keithley2600BSourceMeterBase.DefaultLanPort)
         return null;
      var descriptor = HardwareModelCatalog.BuiltIn.Find(configuration.ModelId, StationDeviceKinds.SourceMeter);
      return descriptor is not null && typeof(Instrument.Implements.Keithley2600BSourceMeterBase).IsAssignableFrom(descriptor.DriverType)
         ? Instrument.Implements.Keithley2600BSourceMeterBase.DefaultDeadSocketTerminationPort
         : null;
   }
}

public sealed class HardwareRuntime : BindableBase
{
   /// <summary>
   /// 状态说明。
   /// </summary>
   public HardwareConnectionStatus Status { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 提示或日志消息。
   /// </summary>
   public string Message { get; internal set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 是否正在请求取消。
   /// </summary>
   public bool IsCancelling { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 设备是否正在被流程占用。
   /// </summary>
   public bool IsInUse { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 取消状态。
   /// </summary>
   internal CancellationTokenSource? Cancellation { get; set; }
   /// <summary>
   /// 是否禁止编辑。
   /// </summary>
   internal bool IsLocked => IsInUse || Status is HardwareConnectionStatus.Connecting or HardwareConnectionStatus.Connected
      or HardwareConnectionStatus.Disconnecting or HardwareConnectionStatus.Reconnecting;
}

/// <summary>
/// 全局硬件目录与通信生命周期。保存成功后才发布配置，页面草稿不会污染其它工位。
/// </summary>
public sealed class HardwareService : IDisposable
{
   /// <summary>
   /// 宿主提供已保存测试型号及当前草稿的引用保护；null 新配置表示删除。
   /// </summary>
   public Func<HardwareInfo?, HardwareInfo?, Task<string>>? ConfigurationGuard { get; set; }
   public event EventHandler<EventArgs>? CatalogChanged;
   /// <summary>
   /// 动作目录是否已加载。
   /// </summary>
   internal bool IsCatalogLoaded { get; private set; }
   private readonly string _storageKey;
   private readonly IHardwareConnectionFactory _factory;
   private readonly IMotionConnectionFactory _motionFactory;
   private readonly ObservableCollection<HardwareInfo> _devices = new();
   private readonly Dictionary<Guid, HardwareRuntime> _runtimes = new();
   private readonly SemaphoreSlim _saveGate = new(1, 1);
   private Task? _initialization;
   private bool _disposed;
   private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
   /// <summary>
   /// 硬件运行时服务。
   /// </summary>
   public HardwareRuntimeService DeviceRuntime { get; }

   /// <summary>
   /// 初始化 HardwareService 实例。
   /// </summary>
   public HardwareService() : this(new HardwareRuntimeService(HardwareDriverRegistry.CreateBuiltIn())) { }
   /// <summary>
   /// 初始化 HardwareService 实例。
   /// </summary>
   /// <param name="runtime">设备运行状态。</param>
   public HardwareService(HardwareRuntimeService runtime) : this("Hardware", new HardwareConnectionFactory(), runtime) { }
   /// <summary>
   /// 初始化 HardwareService 实例。
   /// </summary>
   /// <param name="storageKey">持久化文件的存储键。</param>
   /// <param name="factory">实例工厂。</param>
   /// <param name="runtime">设备运行状态。</param>
   /// <param name="motionFactory">运动控制连接工厂。</param>
   internal HardwareService(string storageKey, IHardwareConnectionFactory factory, HardwareRuntimeService? runtime = null,
      IMotionConnectionFactory? motionFactory = null)
   {
      _storageKey = storageKey;
      _factory = factory;
      _motionFactory = motionFactory ?? new MotionConnectionFactory();
      DeviceRuntime = runtime ?? new HardwareRuntimeService(HardwareDriverRegistry.CreateBuiltIn());
      DeviceRuntime.UsageChanged += OnUsageChanged;
      DeviceRuntime.ConnectionChanged += OnConnectionChanged;
      Devices = new ReadOnlyObservableCollection<HardwareInfo>(_devices);
   }

   /// <summary>
   /// 设备集合。
   /// </summary>
   public ReadOnlyObservableCollection<HardwareInfo> Devices { get; }
   /// <summary>工位绑定和流程访问的设备。双模块机箱按独立的通信会话展开。</summary>
   internal IEnumerable<HardwareInfo> StationDevices => _devices.SelectMany(info => info.StationEndpoints());

   /// <summary>
   /// 将状态更新调度到界面线程并等待完成。
   /// </summary>
   /// <param name="action">流程动作。</param>
   /// <returns>异步返回转换或读取到的指定类型对象。</returns>
   internal Task<T> OnUiAsync<T>(Func<Task<T>> action)
      => _dispatcher.CheckAccess() ? action() : _dispatcher.InvokeAsync(action).Task.Unwrap();

   /// <summary>
   /// 读取已登记来源的可选属性说明。
   /// </summary>
   /// <param name="info">描述信息。</param>
   /// <returns>供驱动层使用的设备描述。</returns>
   internal static HardwareDevice Describe(HardwareInfo info) => new(info.Id,
      info.Kind.ToStationKind(), info.StationDisplayName, info.Kind.UsesModelCatalog() ? info.ModelId : info.Model);

   /// <summary>
   /// 在通信连接变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
   private void OnConnectionChanged(object? sender, HardwareConnectionChanged args)
   {
      void Update()
      {
         if (_disposed) return;
         // 排队的旧会话通知不能覆盖手动断开/重新连接后的状态。
         var state = DeviceRuntime.GetConnectionState(args.DeviceId);
         if (!DeviceRuntime.IsCurrentConnection(args.DeviceId, args.SessionId) || state is null || state != args.State) return;
         if (state == HardwareConnectionState.Failed && args.Error is { } error)
            Serilog.Log.Warning(error, "设备连接中断");
         UpdateConnectionStatus(GetRuntime(args.DeviceId), ToConnectionStatus(state));
         if (FindModuleOwner(args.DeviceId) is { } owner)
         {
            var runtime = GetRuntime(owner.Id);
            if (runtime.Status is not (HardwareConnectionStatus.Connecting or HardwareConnectionStatus.Disconnecting))
               UpdateChassisStatus(owner);
         }
      }
      if (_dispatcher.CheckAccess()) Update();
      else if (!_dispatcher.HasShutdownStarted) _dispatcher.BeginInvoke((Action)Update);
   }

   /// <summary>
   /// 在设备占用状态变化后刷新可编辑状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
   private void OnUsageChanged(object? sender, HardwareUsageChanged args)
   {
      void Update()
      {
         if (_disposed) return;
         GetRuntime(args.DeviceId).IsInUse = DeviceRuntime.IsInUse(args.DeviceId);
         if (FindModuleOwner(args.DeviceId) is { } owner)
            GetRuntime(owner.Id).IsInUse = owner.StationEndpointIds().Any(DeviceRuntime.IsInUse);
      }
      if (_dispatcher.CheckAccess()) Update();
      else if (!_dispatcher.HasShutdownStarted) _dispatcher.BeginInvoke((Action)Update);
   }

   private HardwareInfo? FindModuleOwner(Guid id) =>
      _devices.FirstOrDefault(info => info.HasTwoNetworkModules && info.StationEndpointIds().Contains(id));

   private static HardwareConnectionStatus ToConnectionStatus(HardwareConnectionState? state) => state switch
   {
      HardwareConnectionState.Connected => HardwareConnectionStatus.Connected,
      HardwareConnectionState.Reconnecting => HardwareConnectionStatus.Reconnecting,
      HardwareConnectionState.Connecting => HardwareConnectionStatus.Connecting,
      HardwareConnectionState.Failed => HardwareConnectionStatus.Failed,
      _ => HardwareConnectionStatus.Disconnected
   };

   private static void UpdateConnectionStatus(HardwareRuntime runtime, HardwareConnectionStatus status)
   {
      runtime.Message = status == HardwareConnectionStatus.Failed
         ? Language.LangService.Instance.GetValue("UiCommunicationSessionCouldNotBeEstablished") : "";
      runtime.Status = status;
   }

   /// <summary>机箱需两路在线。单路异常时，工位仍可访问在线模块。</summary>
   private void UpdateChassisStatus(HardwareInfo configuration)
   {
      var allConnected = configuration.StationEndpointIds()
         .All(id => DeviceRuntime.GetConnectionState(id) == HardwareConnectionState.Connected);
      UpdateConnectionStatus(GetRuntime(configuration.Id), allConnected
         ? HardwareConnectionStatus.Connected : HardwareConnectionStatus.Failed);
   }

   /// <summary>批量接管与摘除不会触发模块的通信事件，直接同步实际状态。</summary>
   private void RefreshModuleStatuses(HardwareInfo configuration)
   {
      if (!configuration.HasTwoNetworkModules) return;
      foreach (var id in configuration.StationEndpointIds())
         UpdateConnectionStatus(GetRuntime(id), ToConnectionStatus(DeviceRuntime.GetConnectionState(id)));
   }
   /// <summary>
   /// 异步加载配置并初始化当前对象。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   public Task InitializeAsync()
   {
      lock (_initializationSync)
      {
         // 失败后下一次加载可重试，正在执行的初始化仍由调用方共享。
         if (_initialization is null || _initialization.IsFaulted || _initialization.IsCanceled) _initialization = LoadAsync();
         return _initialization;
      }
   }
   private readonly object _initializationSync = new();
   /// <summary>
   /// 获取设备运行状态。
   /// </summary>
   /// <param name="id">稳定标识。</param>
   /// <returns>指定设备的运行状态。</returns>
   public HardwareRuntime GetRuntime(Guid id)
   {
      if (!_runtimes.TryGetValue(id, out var runtime))
         _runtimes.Add(id, runtime = new HardwareRuntime());
      return runtime;
   }

   /// <summary>
   /// 异步加载持久化配置。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   private async Task LoadAsync()
   {
      // LocalStorage 的反序列化为同步工作，不能借 async 方法名假设它已离开 UI 线程。
      var loaded = await Task.Run(() => LocalStorage.Instance.GetAsync<List<HardwareInfo>>(_storageKey));
      var path = Path.IsPathRooted(_storageKey) ? _storageKey :
         Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", _storageKey);
      if (loaded is null && File.Exists(path))
         throw new InvalidDataException(Language.LangService.Instance.GetValue("UiCannotReadHardwareConfigurationCheckTheFileContentsThe"));
      ValidateCatalog(loaded ?? new());
      void Publish()
      {
         foreach (var info in loaded ?? new()) _devices.Add(info);
         IsCatalogLoaded = true;
         CatalogChanged?.Invoke(this, EventArgs.Empty);
      }
      if (_dispatcher.CheckAccess()) Publish(); else await _dispatcher.InvokeAsync(Publish);
   }

   /// <summary>加载和参数迁移共用校验，禁止导入启动时无法读取的设备目录。</summary>
   internal static void ValidateCatalog(IEnumerable<HardwareInfo> devices)
   {
      var ids = new HashSet<Guid>();
      foreach (var info in devices)
      {
         if (info is null || info.Id == Guid.Empty || !ids.Add(info.Id))
            throw new InvalidDataException(Language.LangService.Instance.GetValue("UiHardwareConfigurationContainsEmptyEntriesEmptyIDsOrDuplicate"));
         if (!Enum.IsDefined(typeof(HardwareKind), info.Kind) || !Enum.IsDefined(typeof(HardwareConnectionMode), info.ConnectionMode))
            throw new InvalidDataException(Language.LangService.Instance.GetValue("UiHardwareConfigurationContainsAnUnknownDeviceOrConnectionType"));
         if (info.Lan is null || info.Serial is null || info.Gpib is null || info.Vxi is null || info.UsbTmc is null)
            throw new InvalidDataException(Language.LangService.Instance.GetValue("UiHardwareConnectionParametersAreMissingConfigureTheDeviceAgain"));
         if (info.Kind.UsesModelCatalog() && HardwareModelCatalog.BuiltIn.Find(info.ModelId, info.Kind.ToStationKind()) is null)
            throw new InvalidDataException(Language.LangService.Instance.Format("UiHardwareModelUnavailableForDevice", info.Name, info.ModelId));
         if (info.SourceRanges is { } profile)
         {
            var error = profile.Validate();
            if (error.Length > 0 || profile.ModelId != info.ModelId) throw new InvalidDataException(Language.LangService.Instance.Format("UiInvalidRangesForDevice01TheOriginalFile", info.Name, (error.Length > 0 ? error : Language.LangService.Instance.GetValue("UiModelMismatch"))));
         }
      }
   }

   /// <summary>
   /// 异步保存当前编辑内容。
   /// </summary>
   /// <param name="draft">未保存的编辑草稿。</param>
   /// <returns>异步保存当前编辑内容是否成功。</returns>
   public async Task<bool> SaveAsync(HardwareInfo draft)
   {
      await InitializeAsync();
      await _saveGate.WaitAsync();
      try
      {
         if (_disposed) throw new ObjectDisposedException(nameof(HardwareService));
         if (draft.Id == Guid.Empty || !string.IsNullOrEmpty(draft.Validate()))
            throw new ArgumentException(draft.Validate().Length > 0 ? draft.Validate() : Language.LangService.Instance.GetValue("UiHardwareIDCannotBeEmpty"));
         if (GetRuntime(draft.Id).IsLocked)
            throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiDisconnectTheDeviceBeforeSavingSettings"));
         var previous = _devices.SingleOrDefault(d => d.Id == draft.Id);
         var descriptor = draft.Kind.UsesModelCatalog()
            ? HardwareModelCatalog.BuiltIn.Find(draft.ModelId, draft.Kind.ToStationKind()) : null;
         var previousId = previous is not null && previous.Kind.UsesModelCatalog()
            ? HardwareModelCatalog.BuiltIn.Find(previous.ModelId, previous.Kind.ToStationKind())?.Id : null;
         if (previousId is not null && previousId != descriptor?.Id) throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiAnExistingDeviceSModelCannotChangeCreateA"));
         if (previous?.SourceRanges is { } oldProfile && draft.SourceRanges is { } updated)
            foreach (var old in oldProfile.Entries)
            {
               var next = updated.Entries.SingleOrDefault(r => r.Id == old.Id);
               if (next is not null && (next.Role != old.Role || next.ProtocolKey != old.ProtocolKey ||
                   Instrument.Units.UnitCatalog.ParseValue(next.Value, next.UnitCode, Instrument.Models.SourceRangeRoles.Get(next.Role).Quantity).BaseValue !=
                   Instrument.Units.UnitCatalog.ParseValue(old.Value, old.UnitCode, Instrument.Models.SourceRangeRoles.Get(old.Role).Quantity).BaseValue))
                  throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiAnExistingRangeSPhysicalMeaningAndProtocolMapping"));
            }
         if (ConfigurationGuard is { } guard)
         {
            var referenceError = await guard(previous, draft);
            if (referenceError.Length > 0) throw new InvalidOperationException(referenceError);
         }
         var current = previous ?? draft;
         await DisconnectSessionsAsync(current);
         var saved = draft.Copy();
         saved.Name = saved.Name.Trim(); saved.Model = saved.Model.Trim();
         saved.Dmm7512Module2IpAddress = saved.Dmm7512Module2IpAddress?.Trim();
         if (descriptor is not null) { saved.ModelId = descriptor.Id; saved.Model = descriptor.DisplayName; }
         if (saved.SourceRanges is { } profile) profile.Revision = (previous?.SourceRanges?.Revision ?? 0) + 1;
         var snapshot = _devices.Select(info => info.Copy()).ToList();
         var index = snapshot.FindIndex(info => info.Id == saved.Id);
         if (index < 0) snapshot.Add(saved); else snapshot[index] = saved;
         if (!await LocalStorage.Instance.WriteAsync(_storageKey, snapshot))
            return false;
         if (index < 0) _devices.Add(saved); else _devices[index] = saved;
         CatalogChanged?.Invoke(this, EventArgs.Empty);
         return true;
      }
      finally { _saveGate.Release(); }
   }

   /// <summary>
   /// 删除当前选中的条目。
   /// </summary>
   /// <param name="id">稳定标识。</param>
   /// <returns>删除当前选中的条目是否成功。</returns>
   public async Task<bool> DeleteAsync(Guid id)
   {
      await InitializeAsync();
      await _saveGate.WaitAsync();
      try
      {
         if (GetRuntime(id).IsLocked)
            throw new InvalidOperationException(Language.LangService.Instance.GetValue("UiDisconnectTheDeviceBeforeDeletingSettings"));
         var index = _devices.ToList().FindIndex(info => info.Id == id);
         if (index < 0) return true;
         var previous = _devices[index];
         if (ConfigurationGuard is { } guard)
         {
            var error = await guard(previous, null);
            if (error.Length > 0) throw new InvalidOperationException(error);
         }
         await DisconnectSessionsAsync(previous);
         var snapshot = _devices.Where(info => info.Id != id).Select(info => info.Copy()).ToList();
         if (!await LocalStorage.Instance.WriteAsync(_storageKey, snapshot)) return false;
         _devices.RemoveAt(index);
         CatalogChanged?.Invoke(this, EventArgs.Empty);
         return true;
      }
      finally { _saveGate.Release(); }
   }

   /// <summary>
   /// 建立设备通信连接。
   /// </summary>
   /// <param name="id">稳定标识。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   public async Task ConnectAsync(Guid id, CancellationToken cancellationToken = default)
   {
      if (Flow.Runtime.RunCoordinator.Shared.IsStopping) return;
      using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      // 手动连接与启动连接都必须等待驱动释放，不能在窗口关闭后留下迟到的连接。
      using var registration = Flow.Runtime.RunCoordinator.Shared.Register(cancellation.Cancel);
      await InitializeAsync();
      if (cancellation.IsCancellationRequested) return;
      if (_disposed) throw new ObjectDisposedException(nameof(HardwareService));
      var runtime = GetRuntime(id);
      if (runtime.IsLocked) return;
      var configuration = _devices.Single(info => info.Id == id).Copy();
      runtime.Cancellation = cancellation;
      runtime.IsCancelling = false;
      runtime.Message = "";
      runtime.Status = HardwareConnectionStatus.Connecting;
      try
      {
         // 清理已失败的旧会话；活动 lease 会在这里原子地拒绝断开。
         await DisconnectSessionsAsync(configuration);
         if (configuration.Kind == HardwareKind.MotionController)
         {
            var client = _motionFactory.Create(configuration);
            try
            {
               using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
               timeout.CancelAfter(int.Parse(configuration.Timeout));
               try { await client.ConnectAsync(timeout.Token); }
               catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
               { throw new TimeoutException(Language.LangService.Instance.GetValue("UiConnectionToMotionControlServerTimedOut")); }
               cancellation.Token.ThrowIfCancellationRequested();
               if (_disposed) throw new OperationCanceledException();
               DeviceRuntime.AttachMotion(Describe(configuration), client);
            }
            catch { client.Dispose(); throw; }
            runtime.Status = HardwareConnectionStatus.Connected;
            return;
         }
         await ConnectInstrumentAsync(configuration, cancellation.Token);
         if (configuration.HasTwoNetworkModules)
         {
            RefreshModuleStatuses(configuration);
            UpdateChassisStatus(configuration);
         }
         else runtime.Status = HardwareConnectionStatus.Connected;
      }
      catch (OperationCanceledException)
      {
         runtime.Status = HardwareConnectionStatus.Disconnected;
      }
      catch (Exception ex)
      {
         runtime.Status = HardwareConnectionStatus.Failed;
         Serilog.Log.Warning(ex, "设备 {DeviceName} 连接失败", configuration.Name);
         runtime.Message = Language.LangService.Instance.GetValue(ex is DllNotFoundException or FileNotFoundException or TypeInitializationException
            ? "UiCommunicationDriverUnavailableCheckTheVISARuntime" : "UiCommunicationSessionCouldNotBeEstablished");
      }
      finally
      {
         runtime.Cancellation = null;
         runtime.IsCancelling = false;
      }
   }

   /// <summary>全部端点打开成功后才交给运行时。失败或取消时释放本次已经创建的连接。</summary>
   private async Task ConnectInstrumentAsync(HardwareInfo configuration, CancellationToken cancellationToken)
   {
      var error = configuration.Validate();
      if (error.Length > 0) throw new ArgumentException(error);
      var endpoints = configuration.StationEndpoints().ToArray();
      var mode = HardwareConnectionRules.ToInstrumentMode(configuration.ConnectionMode);
      var sessions = new List<(HardwareDevice, ICommunication, InstrumentConnectionMode)>(endpoints.Length);
      try
      {
         // Open 是同步驱动调用。收到取消后等待 Open 返回，避免泄漏迟到的连接。
         await Task.Run(() =>
         {
            foreach (var endpoint in endpoints)
            {
               cancellationToken.ThrowIfCancellationRequested();
               var device = Describe(endpoint);
               var connection = _factory.Create(endpoint);
               sessions.Add((device, connection, mode));
               connection.Open();
               cancellationToken.ThrowIfCancellationRequested();
               if (!connection.IsConnected)
                  throw new IOException($"{device.Name} ({endpoint.Endpoint}): {Language.LangService.Instance.GetValue("UiCommunicationSessionCouldNotBeEstablished")}");
            }
         });
         cancellationToken.ThrowIfCancellationRequested();
         if (_disposed) throw new OperationCanceledException();
         DeviceRuntime.Attach(sessions);
      }
      catch
      {
         foreach (var (device, connection, _) in sessions)
         {
            try { connection.Dispose(); }
            catch (Exception ex) { Serilog.Log.Warning(ex, "释放设备 {DeviceName} 的通信会话失败", device.Name); }
         }
         throw;
      }
   }

   /// <summary>先原子检查全部模块的占用状态，再关闭会话并刷新工位状态。</summary>
   private Task DisconnectSessionsAsync(HardwareInfo configuration)
   {
      // 保留同步抛出的占用错误，手动断开可在更新卡片前将其交给调用者。
      var disconnect = DeviceRuntime.DisconnectAsync(configuration.StationEndpointIds());
      RefreshModuleStatuses(configuration);
      return disconnect;
   }

   /// <summary>
   /// 取消通信连接。
   /// </summary>
   /// <param name="id">稳定标识。</param>
   public void CancelConnection(Guid id)
   {
      var runtime = GetRuntime(id);
      if (runtime.Cancellation is null) return;
      runtime.IsCancelling = true;
      runtime.Cancellation.Cancel();
   }

   /// <summary>
   /// 断开设备通信连接。
   /// </summary>
   /// <param name="id">稳定标识。</param>
   /// <returns>表示异步操作完成的任务。</returns>
   public async Task DisconnectAsync(Guid id)
   {
      if (Flow.Runtime.RunCoordinator.Shared.IsStopping) return;
      using var registration = Flow.Runtime.RunCoordinator.Shared.Register(() => { });
      var runtime = GetRuntime(id);
      if (runtime.Status is not (HardwareConnectionStatus.Connected or HardwareConnectionStatus.Reconnecting or HardwareConnectionStatus.Failed)) return;
      // 在更改界面状态前原子地拒绝占用；设备服务负责连接的唯一释放。
      var configuration = _devices.Single(info => info.Id == id);
      var disconnect = DisconnectSessionsAsync(configuration);
      runtime.Status = HardwareConnectionStatus.Disconnecting;
      try
      {
         await disconnect;
         runtime.Message = "";
         runtime.Status = HardwareConnectionStatus.Disconnected;
      }
      catch (Exception ex)
      {
         runtime.Status = HardwareConnectionStatus.Failed;
         Serilog.Log.Warning(ex, "关闭设备连接失败");
         runtime.Message = Language.LangService.Instance.GetValue("UiFailedToCloseConnection");
      }
   }

   /// <summary>
   /// 连接已配置为启动时自动连接的设备。
   /// </summary>
   /// <returns>表示异步操作完成的任务。</returns>
   public async Task ConnectOnStartupAsync(CancellationToken cancellationToken = default)
   {
      await InitializeAsync();
      cancellationToken.ThrowIfCancellationRequested();
      await Task.WhenAll(_devices.Where(info => info.AutoConnect).Select(info => ConnectAsync(info.Id, cancellationToken)));
   }

   /// <summary>
   /// 获取可用串口列表。
   /// </summary>
   /// <returns>当前系统可以发现的串口名称。</returns>
   public static IReadOnlyList<string> GetSerialPorts()
   {
      using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM");
      return key?.GetValueNames().Select(name => key.GetValue(name)?.ToString())
         .Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name!)
         .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray()
         ?? Array.Empty<string>();
   }

   /// <summary>
   /// 尝试扫描当前系统的 USB-TMC VISA 资源列表。
   /// </summary>
   public static bool TryGetUsbVisaResources(out IReadOnlyList<string> resources, out Exception? error)
      => VisaResourceDiscovery.TryFindResources(out resources, out error, "USB?*::INSTR");

   /// <summary>
   /// 释放当前实例使用的资源。
   /// </summary>
   public void Dispose()
   {
      if (_disposed) return;
      _disposed = true;
      DeviceRuntime.UsageChanged -= OnUsageChanged;
      DeviceRuntime.ConnectionChanged -= OnConnectionChanged;
      foreach (var runtime in _runtimes.Values)
      {
         runtime.Cancellation?.Cancel();
      }
      DeviceRuntime.Dispose();
   }
}
