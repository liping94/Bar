using System.ComponentModel;
using System.Windows;
using BarChip.View.Models;
using BarChip.View.Services;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

/// <summary>工位中的只读硬件引用。名称来自已保存目录，状态来自同一个运行会话。</summary>
public sealed class HardwareReferenceViewModel : BindableBase
{
   private HardwareInfo? _configuration;
   private HardwareRuntime? _runtime;

   internal HardwareReferenceViewModel(Guid? id, HardwareKind kind)
   {
      Id = id;
      Kind = kind;
   }

   public Guid? Id { get; }
   public HardwareKind Kind { get; }
   public string TypeName => Kind.Title();
   public bool IsMissing => Id.HasValue && _configuration is null;
   public bool HasSelection => Id.HasValue;
   public bool HasStatus => HasSelection;
   public bool HasModel => !string.IsNullOrEmpty(Model);
   public string Name => _configuration?.Name ?? (IsMissing ? "原设备已移除" : "未选择");
   public string Model => _configuration?.Model ?? "";
   public string Endpoint => _configuration?.Endpoint ?? (IsMissing ? Id.ToString()! : "");
   public HardwareConnectionStatus Status => IsMissing ? HardwareConnectionStatus.Failed
      : _runtime?.Status ?? HardwareConnectionStatus.Disconnected;
   public string StatusText => IsMissing ? "不可用" : _runtime?.IsInUse == true ? "流程使用中"
      : _runtime?.IsCancelling == true ? "正在取消…" : Status switch
   {
      HardwareConnectionStatus.Connected => "已连接",
      HardwareConnectionStatus.Connecting => "连接中",
      HardwareConnectionStatus.Reconnecting => "正在重连",
      HardwareConnectionStatus.Disconnecting => "正在断开",
      HardwareConnectionStatus.Failed => "连接失败",
      _ => "未连接"
   };
   public string Detail => IsMissing ? "原设备已从硬件目录移除，请重新选择。"
      : string.IsNullOrEmpty(_runtime?.Message) ? Name : _runtime.Message;

   internal void Update(HardwareInfo? configuration, HardwareRuntime? runtime)
   {
      _configuration = configuration;
      if (!ReferenceEquals(_runtime, runtime))
      {
         if (_runtime is not null) PropertyChangedEventManager.RemoveHandler(_runtime, OnRuntimeChanged, "");
         _runtime = runtime;
         if (_runtime is not null) PropertyChangedEventManager.AddHandler(_runtime, OnRuntimeChanged, "");
      }
      foreach (var property in new[] { nameof(Name), nameof(Model), nameof(Endpoint), nameof(HasModel), nameof(IsMissing),
         nameof(Status), nameof(StatusText), nameof(Detail) })
         RaisePropertyChanged(property);
   }

   private void OnRuntimeChanged(object? sender, PropertyChangedEventArgs args)
   {
      RaisePropertyChanged(nameof(Status));
      RaisePropertyChanged(nameof(StatusText));
      RaisePropertyChanged(nameof(Detail));
   }
}
