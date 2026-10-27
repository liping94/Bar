using System.ComponentModel;
using System.Windows;
using BarChip.View.Models;
using BarChip.View.Services;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

/// <summary>
/// 工位中的只读硬件引用。名称来自已保存目录，状态来自同一个运行会话。
/// </summary>
public sealed class HardwareReferenceViewModel : BindableBase
{
   private HardwareInfo? _configuration;
   private HardwareRuntime? _runtime;

   /// <summary>
   /// 初始化 HardwareReferenceViewModel 实例。
   /// </summary>
   /// <param name="id">稳定标识。</param>
   /// <param name="kind">种类。</param>
   internal HardwareReferenceViewModel(Guid? id, HardwareKind kind)
   {
      Id = id;
      Kind = kind;
   }

   /// <summary>
   /// 稳定标识。
   /// </summary>
   public Guid? Id { get; }
   /// <summary>
   /// 种类。
   /// </summary>
   public HardwareKind Kind { get; }
   /// <summary>
   /// 类型名称。
   /// </summary>
   public string TypeName => Kind.Title();
   /// <summary>
   /// 引用的对象是否缺失。
   /// </summary>
   public bool IsMissing => Id.HasValue && _configuration is null;
   /// <summary>
   /// 是否具有当前选择。
   /// </summary>
   public bool HasSelection => Id.HasValue;
   /// <summary>
   /// 是否具有状态说明。
   /// </summary>
   public bool HasStatus => HasSelection;
   /// <summary>
   /// 是否具有型号或编辑模型。
   /// </summary>
   public bool HasModel => !string.IsNullOrEmpty(Model);
   /// <summary>
   /// 名称。
   /// </summary>
   public string Name => _configuration?.Name ?? (IsMissing ? "原设备已移除" : "未选择");
   /// <summary>
   /// 型号或编辑模型。
   /// </summary>
   public string Model => _configuration?.Model ?? "";
   /// <summary>
   /// 连接端点。
   /// </summary>
   public string Endpoint => _configuration?.Endpoint ?? (IsMissing ? Id.ToString()! : "");
   /// <summary>
   /// 状态说明。
   /// </summary>
   public HardwareConnectionStatus Status => IsMissing ? HardwareConnectionStatus.Failed
      : _runtime?.Status ?? HardwareConnectionStatus.Disconnected;
   /// <summary>
   /// 状态说明文本。
   /// </summary>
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
   /// <summary>
   /// 详细信息。
   /// </summary>
   public string Detail => IsMissing ? "原设备已从硬件目录移除，请重新选择。"
      : string.IsNullOrEmpty(_runtime?.Message) ? Name : _runtime.Message;

   /// <summary>
   /// 更新当前对象的显示或运行状态。
   /// </summary>
   /// <param name="configuration">配置信息。</param>
   /// <param name="runtime">设备运行状态。</param>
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

   /// <summary>
   /// 在设备运行状态变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
   private void OnRuntimeChanged(object? sender, PropertyChangedEventArgs args)
   {
      RaisePropertyChanged(nameof(Status));
      RaisePropertyChanged(nameof(StatusText));
      RaisePropertyChanged(nameof(Detail));
   }
}
