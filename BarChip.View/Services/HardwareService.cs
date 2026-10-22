using System.Collections.ObjectModel;
using System.IO;
using BarChip.View.Models;
using FileOperation;
using Instrument.Implements;
using Instrument.Interfaces;
using Microsoft.Win32;
using Prism.Mvvm;
using BarChip.Hardware;
using BarChip.Hardware.Abstractions;
using System.Windows.Threading;
using TcpCommunication;

namespace BarChip.View.Services;

public interface IHardwareConnectionFactory
{
   ICommunication Create(HardwareInfo configuration);
}

/// <summary>复用 Instrument 通信层；只建立通信会话，不在配置页执行测量或输出命令。</summary>
public sealed class HardwareConnectionFactory : IHardwareConnectionFactory
{
   public ICommunication Create(HardwareInfo configuration)
   {
      var error = configuration.Validate();
      if (error.Length > 0)
         throw new ArgumentException(error);
      if (configuration.Kind == HardwareKind.MotionController)
         throw new ArgumentException("运动控制须使用运控客户端工厂。");
      var timeout = int.Parse(configuration.Timeout);
      return configuration.ConnectionMode switch
      {
         HardwareConnectionMode.Lan => new Instrument.Implements.TcpCommunication(configuration.Lan.IpAddress.Trim(),
            int.Parse(configuration.Lan.Port), timeout),
         HardwareConnectionMode.Serial => new VisaCommunication(
            $"ASRL{int.Parse(configuration.Serial.PortName[3..])}::INSTR", timeout, new SerialCommunicationOptions
            {
               BaudRate = configuration.Serial.BaudRate, DataBits = configuration.Serial.DataBits,
               Parity = configuration.Serial.Parity, StopBits = configuration.Serial.StopBits,
               FlowControl = configuration.Serial.FlowControl
            }),
         HardwareConnectionMode.Gpib => new VisaCommunication(
            $"GPIB{int.Parse(configuration.Gpib.Board)}::{int.Parse(configuration.Gpib.Address)}::INSTR", timeout),
         HardwareConnectionMode.Vxi11 => new VisaCommunication(
            $"TCPIP0::{configuration.Vxi.IpAddress.Trim()}::{configuration.Vxi.InstrumentName.Trim()}::INSTR", timeout),
         _ => throw new NotSupportedException("不支持的连接方式。")
      };
   }
}

public sealed class HardwareRuntime : BindableBase
{
   public HardwareConnectionStatus Status { get; internal set => SetProperty(ref field, value); }
   public string Message { get; internal set => SetProperty(ref field, value); } = "";
   public bool IsCancelling { get; internal set => SetProperty(ref field, value); }
   public bool IsInUse { get; internal set => SetProperty(ref field, value); }
   public string DriverMessage { get; internal set => SetProperty(ref field, value); } = "";
   public ObservableCollection<string> Log { get; } = new();
   internal CancellationTokenSource? Cancellation { get; set; }
   internal bool IsLocked => IsInUse || Status is HardwareConnectionStatus.Connecting or HardwareConnectionStatus.Connected
      or HardwareConnectionStatus.Disconnecting or HardwareConnectionStatus.Reconnecting;

   internal void AddLog(string message)
   {
      Log.Insert(0, $"{DateTime.Now:HH:mm:ss}  {message}");
      while (Log.Count > 10) Log.RemoveAt(Log.Count - 1);
   }
}

/// <summary>全局硬件目录与通信生命周期。保存成功后才发布配置，页面草稿不会污染其它工位。</summary>
public sealed class HardwareService : IDisposable
{
   private readonly string _storageKey;
   private readonly IHardwareConnectionFactory _factory;
   private readonly IMotionConnectionFactory _motionFactory;
   private readonly ObservableCollection<HardwareInfo> _devices = new();
   private readonly Dictionary<Guid, HardwareRuntime> _runtimes = new();
   private readonly SemaphoreSlim _saveGate = new(1, 1);
   private Task? _initialization;
   private bool _disposed;
   private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
   public HardwareRuntimeService DeviceRuntime { get; }

   public HardwareService() : this(new HardwareRuntimeService(HardwareDriverRegistry.CreateBuiltIn())) { }
   public HardwareService(HardwareRuntimeService runtime) : this("Hardware", new HardwareConnectionFactory(), runtime) { }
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

   public ReadOnlyObservableCollection<HardwareInfo> Devices { get; }
   internal Task<T> OnUiAsync<T>(Func<Task<T>> action)
      => _dispatcher.CheckAccess() ? action() : _dispatcher.InvokeAsync(action).Task.Unwrap();

   internal static HardwareDevice Describe(HardwareInfo info) => new(info.Id,
      info.Kind switch
      {
         HardwareKind.SourceMeter => StationDeviceKinds.SourceMeter,
         HardwareKind.Spectrometer => StationDeviceKinds.Spectrometer,
         HardwareKind.MotionController => StationDeviceKinds.MotionController,
         _ => throw new ArgumentException("未知设备类型。")
      },
      info.Name, info.Model);

   private void OnConnectionChanged(object? sender, HardwareConnectionChanged args)
   {
      void Update()
      {
         if (_disposed) return;
         // 排队的旧会话通知不能覆盖手动断开/重新连接后的状态。
         var state = DeviceRuntime.GetMotionState(args.DeviceId);
         if (state is null || state != args.State) return;
         var runtime = GetRuntime(args.DeviceId);
         runtime.Status = state switch
         {
            TcpConnectionState.Connected => HardwareConnectionStatus.Connected,
            TcpConnectionState.Reconnecting => HardwareConnectionStatus.Reconnecting,
            TcpConnectionState.Connecting => HardwareConnectionStatus.Connecting,
            TcpConnectionState.Failed => HardwareConnectionStatus.Failed,
            _ => HardwareConnectionStatus.Disconnected
         };
         runtime.Message = state == TcpConnectionState.Failed ? args.Error?.Message ?? "运控连接失败，请重新连接。" : "";
         runtime.AddLog(state == TcpConnectionState.Connected ? "运控连接已恢复。"
            : state == TcpConnectionState.Reconnecting ? "运控连接中断，正在重连。" : runtime.Message);
      }
      if (_dispatcher.CheckAccess()) Update();
      else if (!_dispatcher.HasShutdownStarted) _dispatcher.BeginInvoke((Action)Update);
   }

   private void OnUsageChanged(object? sender, HardwareUsageChanged args)
   {
      void Update()
      {
         if (!_disposed) GetRuntime(args.DeviceId).IsInUse = DeviceRuntime.IsInUse(args.DeviceId);
      }
      if (_dispatcher.CheckAccess()) Update();
      else if (!_dispatcher.HasShutdownStarted) _dispatcher.BeginInvoke((Action)Update);
   }
   public Task InitializeAsync() => _initialization ??= LoadAsync();
   public HardwareRuntime GetRuntime(Guid id)
   {
      if (!_runtimes.TryGetValue(id, out var runtime))
         _runtimes.Add(id, runtime = new HardwareRuntime());
      return runtime;
   }

   private async Task LoadAsync()
   {
      // LocalStorage 的反序列化为同步工作，不能借 async 方法名假设它已离开 UI 线程。
      var loaded = await Task.Run(() => LocalStorage.Instance.GetAsync<List<HardwareInfo>>(_storageKey));
      var path = Path.IsPathRooted(_storageKey) ? _storageKey :
         Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pss", "Storage", _storageKey);
      if (loaded is null && File.Exists(path))
         throw new InvalidDataException("硬件配置文件无法读取，请检查文件内容。原文件未修改。");
      var ids = new HashSet<Guid>();
      foreach (var info in loaded ?? new())
      {
         if (info is null || info.Id == Guid.Empty || !ids.Add(info.Id))
            throw new InvalidDataException("硬件配置存在空项、空 ID 或重复 ID。");
         if (!Enum.IsDefined(typeof(HardwareKind), info.Kind) || !Enum.IsDefined(typeof(HardwareConnectionMode), info.ConnectionMode))
            throw new InvalidDataException("硬件配置包含未知设备类型或连接方式。");
         info.Lan ??= new(); info.Serial ??= new(); info.Gpib ??= new(); info.Vxi ??= new();
      }
      void Publish() { foreach (var info in loaded ?? new()) _devices.Add(info); }
      if (_dispatcher.CheckAccess()) Publish(); else await _dispatcher.InvokeAsync(Publish);
   }

   public async Task<bool> SaveAsync(HardwareInfo draft)
   {
      await InitializeAsync();
      await _saveGate.WaitAsync();
      try
      {
         if (_disposed) throw new ObjectDisposedException(nameof(HardwareService));
         if (draft.Id == Guid.Empty || !string.IsNullOrEmpty(draft.Validate()))
            throw new ArgumentException(draft.Validate().Length > 0 ? draft.Validate() : "硬件 ID 不能为空。");
         if (GetRuntime(draft.Id).IsLocked)
            throw new InvalidOperationException("请先断开设备，再保存配置。");
         await DeviceRuntime.DisconnectAsync(draft.Id);
         var saved = draft.Copy();
         saved.Name = saved.Name.Trim(); saved.Model = saved.Model.Trim();
         var snapshot = _devices.Select(info => info.Copy()).ToList();
         var index = snapshot.FindIndex(info => info.Id == saved.Id);
         if (index < 0) snapshot.Add(saved); else snapshot[index] = saved;
         if (!await LocalStorage.Instance.WriteAsync(_storageKey, snapshot))
            return false;
         if (index < 0) _devices.Add(saved); else _devices[index] = saved;
         return true;
      }
      finally { _saveGate.Release(); }
   }

   public async Task<bool> DeleteAsync(Guid id)
   {
      await InitializeAsync();
      await _saveGate.WaitAsync();
      try
      {
         if (GetRuntime(id).IsLocked)
            throw new InvalidOperationException("请先断开设备，再删除配置。");
         await DeviceRuntime.DisconnectAsync(id);
         var index = _devices.ToList().FindIndex(info => info.Id == id);
         if (index < 0) return true;
         var snapshot = _devices.Where(info => info.Id != id).Select(info => info.Copy()).ToList();
         if (!await LocalStorage.Instance.WriteAsync(_storageKey, snapshot)) return false;
         _devices.RemoveAt(index);
         return true;
      }
      finally { _saveGate.Release(); }
   }

   public async Task ConnectAsync(Guid id)
   {
      await InitializeAsync();
      if (_disposed) throw new ObjectDisposedException(nameof(HardwareService));
      var runtime = GetRuntime(id);
      if (runtime.IsLocked) return;
      var configuration = _devices.Single(info => info.Id == id).Copy();
      using var cancellation = new CancellationTokenSource();
      runtime.Cancellation = cancellation;
      runtime.IsCancelling = false;
      runtime.Message = "";
      runtime.Status = HardwareConnectionStatus.Connecting;
      runtime.AddLog($"正在连接 {configuration.Endpoint}");
      try
      {
         // 清理已失败的旧会话；活动 lease 会在这里原子地拒绝断开。
         await DeviceRuntime.DisconnectAsync(id);
         if (configuration.Kind == HardwareKind.MotionController)
         {
            var client = _motionFactory.Create(configuration);
            try
            {
               using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
               timeout.CancelAfter(int.Parse(configuration.Timeout));
               try { await client.ConnectAsync(timeout.Token); }
               catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
               { throw new TimeoutException("连接运动控制服务器超时。"); }
               cancellation.Token.ThrowIfCancellationRequested();
               if (_disposed) throw new OperationCanceledException();
               DeviceRuntime.AttachMotion(Describe(configuration), client);
            }
            catch { client.Dispose(); throw; }
            runtime.Status = HardwareConnectionStatus.Connected;
            runtime.DriverMessage = "";
            runtime.AddLog("运动控制服务器已连接。");
            return;
         }
         // Open 是同步驱动调用。取消后等待驱动返回并释放，防止迟到的成功连接泄漏或重复占用端口。
         var connection = await Task.Run(() =>
         {
            ICommunication? created = null;
            try
            {
               cancellation.Token.ThrowIfCancellationRequested();
               created = _factory.Create(configuration);
               created.Open();
               cancellation.Token.ThrowIfCancellationRequested();
               if (!created.IsConnected) throw new IOException("通信会话未能建立。");
               return created;
            }
            catch { created?.Dispose(); throw; }
         });
         if (_disposed || cancellation.IsCancellationRequested)
         {
            connection.Dispose();
            throw new OperationCanceledException();
         }
         try { DeviceRuntime.Attach(Describe(configuration), connection); }
         catch { connection.Dispose(); throw; }
         runtime.Status = HardwareConnectionStatus.Connected;
         runtime.DriverMessage = DeviceRuntime.SupportsDriver(Describe(configuration))
            ? "测量驱动已注册，流程使用时创建实例。" : $"通信已连接；型号“{configuration.Model}”尚未注册测量驱动。";
         runtime.AddLog("通信连接已建立。");
      }
      catch (OperationCanceledException)
      {
         runtime.Status = HardwareConnectionStatus.Disconnected;
         runtime.AddLog("连接已取消。");
      }
      catch (Exception ex)
      {
         runtime.Status = HardwareConnectionStatus.Failed;
         runtime.Message = ex is DllNotFoundException or FileNotFoundException or TypeInitializationException
            ? $"通信驱动不可用，请检查 VISA 运行环境。{ex.Message}" : ex.Message;
         runtime.AddLog(runtime.Message);
      }
      finally
      {
         runtime.Cancellation = null;
         runtime.IsCancelling = false;
      }
   }

   public void CancelConnection(Guid id)
   {
      var runtime = GetRuntime(id);
      if (runtime.Cancellation is null) return;
      runtime.IsCancelling = true;
      runtime.Cancellation.Cancel();
   }

   public async Task DisconnectAsync(Guid id)
   {
      var runtime = GetRuntime(id);
      if (runtime.Status is not (HardwareConnectionStatus.Connected or HardwareConnectionStatus.Reconnecting or HardwareConnectionStatus.Failed)) return;
      // 在更改界面状态前原子地拒绝占用；设备服务负责连接的唯一释放。
      var disconnect = DeviceRuntime.DisconnectAsync(id);
      runtime.Status = HardwareConnectionStatus.Disconnecting;
      try
      {
         await disconnect;
         runtime.Message = "";
         runtime.DriverMessage = "";
         runtime.Status = HardwareConnectionStatus.Disconnected;
         runtime.AddLog("连接已断开。");
      }
      catch (Exception ex)
      {
         runtime.Status = HardwareConnectionStatus.Failed;
         runtime.Message = $"关闭连接失败：{ex.Message}";
      }
   }

   public async Task ConnectOnStartupAsync()
   {
      await InitializeAsync();
      await Task.WhenAll(_devices.Where(info => info.AutoConnect).Select(info => ConnectAsync(info.Id)));
   }

   public static IReadOnlyList<string> GetSerialPorts()
   {
      using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM");
      return key?.GetValueNames().Select(name => key.GetValue(name)?.ToString())
         .Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name!)
         .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray()
         ?? Array.Empty<string>();
   }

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
