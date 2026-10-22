using System.ComponentModel;
using BarChip.View.Models;
using BarChip.View.Services;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

/// <summary>每台设备保留独立编辑草稿，切换选择不会丢失未保存修改。</summary>
public sealed class HardwareItemViewModel : BindableBase, IDisposable
{
   private HardwareInfo? _saved;
   private HardwareInfo _draft;
   private readonly HardwareInfo _initial;

   public HardwareItemViewModel(HardwareInfo info, HardwareRuntime runtime, bool isNew = false)
   {
      _saved = isNew ? null : info.Copy();
      _draft = info.Copy();
      _initial = info.Copy();
      Runtime = runtime;
      Subscribe(_draft);
      runtime.PropertyChanged += OnRuntimeChanged;
   }

   public HardwareRuntime Runtime { get; }
   public HardwareInfo Draft => _draft;
   public Guid Id => Draft.Id;
   public bool IsDirty => _saved is null || _saved.Fingerprint() != Draft.Fingerprint();
   public bool HasSavedConfiguration => _saved is not null;
   public bool CanEdit => !Runtime.IsLocked;
   public bool IsFailed => Runtime.Status == HardwareConnectionStatus.Failed;
   public string TypeName => Draft.Kind.Title();
   public HardwareSettings Connection => Draft.Connection;
   public string Endpoint => Draft.Endpoint;
   public string StatusText => Runtime.IsInUse ? "流程使用中" : Runtime.IsCancelling ? "正在取消…" : Runtime.Status switch
   {
      HardwareConnectionStatus.Connecting => "连接中",
      HardwareConnectionStatus.Reconnecting => "正在重连",
      HardwareConnectionStatus.Connected => "已连接",
      HardwareConnectionStatus.Disconnecting => "正在断开",
      HardwareConnectionStatus.Failed => "连接失败",
      _ => "未连接"
   };
   public string ModeText => Modes.SingleOrDefault(mode => mode.Value == Draft.ConnectionMode)?.Title ?? "未知连接";
   public string SaveText => IsDirty ? "有未保存的修改" : "配置已保存";
   public string ConnectText => Runtime.IsInUse ? "流程使用中" : Runtime.IsCancelling ? "正在取消…" : Runtime.Status switch
   {
      HardwareConnectionStatus.Connected => "断开连接",
      HardwareConnectionStatus.Reconnecting => "断开连接",
      HardwareConnectionStatus.Connecting => "取消连接",
      HardwareConnectionStatus.Disconnecting => "正在断开",
      _ when IsDirty => "保存并连接",
      HardwareConnectionStatus.Failed => "重新连接",
      _ => "连接设备"
   };
   public IReadOnlyList<HardwareChoice<HardwareConnectionMode>> Modes => Draft.Kind == HardwareKind.MotionController
      ? new[] { new HardwareChoice<HardwareConnectionMode>(HardwareConnectionMode.Lan, "TCP/IP") }
      : Draft.Kind == HardwareKind.SourceMeter
      ? new[] { new HardwareChoice<HardwareConnectionMode>(HardwareConnectionMode.Lan, "网口 LAN"), new(HardwareConnectionMode.Serial, "串口 Serial") }
      : new[] { new HardwareChoice<HardwareConnectionMode>(HardwareConnectionMode.Lan, "网口 LAN"), new(HardwareConnectionMode.Gpib, "GPIB"), new(HardwareConnectionMode.Vxi11, "VXI-11") };

   public void MarkSaved(HardwareInfo saved)
   {
      _saved = saved.Copy();
      ReplaceDraft(saved.Copy());
   }

   public void Revert() => ReplaceDraft((_saved ?? _initial).Copy());
   private void ReplaceDraft(HardwareInfo draft)
   {
      Unsubscribe(_draft);
      _draft = draft;
      Subscribe(_draft);
      RaisePropertyChanged(nameof(Draft));
      Notify();
   }
   private void Subscribe(HardwareInfo info)
   {
      foreach (var settings in Settings(info)) settings.PropertyChanged += OnEdited;
   }
   private void Unsubscribe(HardwareInfo info)
   {
      foreach (var settings in Settings(info)) settings.PropertyChanged -= OnEdited;
   }
   private static IEnumerable<HardwareSettings> Settings(HardwareInfo info) =>
      new HardwareSettings[] { info, info.Lan, info.Serial, info.Gpib, info.Vxi };
   private void OnEdited(object? sender, PropertyChangedEventArgs args) => Notify();
   private void OnRuntimeChanged(object? sender, PropertyChangedEventArgs args) => Notify();
   private void Notify()
   {
      foreach (var property in new[] { nameof(IsDirty), nameof(HasSavedConfiguration), nameof(CanEdit),
         nameof(Connection), nameof(Endpoint), nameof(StatusText), nameof(IsFailed), nameof(ConnectText), nameof(ModeText), nameof(SaveText) })
         RaisePropertyChanged(property);
   }
   public void Dispose()
   {
      Unsubscribe(_draft);
      Runtime.PropertyChanged -= OnRuntimeChanged;
   }
}
