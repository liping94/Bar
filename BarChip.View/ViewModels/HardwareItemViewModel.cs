using BarChip.View.Services.Devices;
using BarChip.Hardware;
using System.ComponentModel;
using BarChip.View.Models;
using Instrument.Models;
using Prism.Mvvm;

namespace BarChip.View.ViewModels;

/// <summary>
/// 每台设备保留独立编辑草稿，切换选择不会丢失未保存修改。
/// </summary>
public sealed class HardwareItemViewModel : Share.Localization.LocalizedBindableBase, IDisposable
{
   private HardwareInfo? _saved;
   private HardwareInfo _draft;
   private readonly HardwareInfo _initial;

   /// <summary>
   /// 初始化 HardwareItemViewModel 实例。
   /// </summary>
   /// <param name="info">描述信息。</param>
   /// <param name="runtime">设备运行状态。</param>
   /// <param name="isNew">是否为新建条目。</param>
   /// <param name="hardware">硬件访问服务。</param>
   public HardwareItemViewModel(HardwareInfo info, HardwareRuntime runtime, bool isNew = false, HardwareService? hardware = null)
   {
      _saved = isNew ? null : info.Copy();
      _draft = info.Copy();
      _initial = info.Copy();
      Runtime = runtime;
      Subscribe(_draft);
      runtime.PropertyChanged += OnRuntimeChanged;
      Ranges = new SourceMeterRangesViewModel(this, hardware);
   }

   /// <summary>
   /// 设备运行状态。
   /// </summary>
   public HardwareRuntime Runtime { get; }
   /// <summary>
   /// 范围集合。
   /// </summary>
   public SourceMeterRangesViewModel Ranges { get; }
   /// <summary>
   /// 是否源表接口。
   /// </summary>
   public bool IsSourceMeter => Draft.Kind == HardwareKind.SourceMeter;
   public bool UsesModelCatalog => Draft.Kind.UsesModelCatalog();
   public bool UsesManualModel => !UsesModelCatalog;
   public IReadOnlyList<HardwareModelDescriptor> Models => HardwareModelCatalog.BuiltIn.ForKind(Draft.Kind.ToStationKind());

   public HardwareModelDescriptor? SelectedModel
   {
      get => HardwareModelCatalog.BuiltIn.Find(Draft.ModelId, Draft.Kind.ToStationKind());
      set
      {
         if (value is null || !value.Supports(Draft.Kind.ToStationKind()) || value.Id == SelectedModel?.Id || !CanChooseModel) return;
         Draft.ModelId = value.Id;
         Draft.Model = value.DisplayName;
         if (Draft.HasTwoNetworkModules && string.IsNullOrWhiteSpace(Draft.Lan.Port))
            Draft.Lan.Port = "5025";
         if (!Draft.HasTwoNetworkModules)
            Draft.Dmm7512Module2IpAddress = null;
         if (IsSourceMeter)
            Draft.SourceRanges = new() { ModelId = value.Id, CapabilityVersion = SourceRangeCapabilities.ForDriver(value.DriverType).Version };
      }
   }

   public HardwareModelDescriptor? SelectedSourceMeterModel => IsSourceMeter ? SelectedModel : null;

   /// <summary>
   /// 是否允许选择测试型号。
   /// </summary>
   public bool CanChooseModel => CanEdit && (!HasSavedConfiguration || SelectedModel is null) && (Draft.SourceRanges?.Entries.Count ?? 0) == 0;
   /// <summary>
   /// 未保存的编辑草稿。
   /// </summary>
   public HardwareInfo Draft => _draft;
   /// <summary>
   /// 稳定标识。
   /// </summary>
   public Guid Id => Draft.Id;
   /// <summary>
   /// 是否存在未保存的修改。
   /// </summary>
   public bool IsDirty => _saved is null || _saved.Fingerprint() != Draft.Fingerprint();
   /// <summary>
   /// 是否存在已保存配置。
   /// </summary>
   public bool HasSavedConfiguration => _saved is not null;
   /// <summary>
   /// 是否允许编辑。
   /// </summary>
   public bool CanEdit => !Runtime.IsLocked;
   /// <summary>
   /// 操作是否失败。
   /// </summary>
   public bool IsFailed => Runtime.Status == HardwareConnectionStatus.Failed;
   /// <summary>
   /// 类型名称。
   /// </summary>
   [Language.LocalizedProperty] public string TypeName => Draft.Kind.Title();
   /// <summary>
   /// 通信连接。
   /// </summary>
   public HardwareSettings Connection => Draft.Connection;
   /// <summary>当前型号是否在同一设备卡片中编辑两个模块的地址。</summary>
   public bool HasTwoNetworkModules => Draft.HasTwoNetworkModules;
   /// <summary>
   /// 连接端点。
   /// </summary>
   public string Endpoint => Draft.Endpoint;
   /// <summary>
   /// 状态说明文本。
   /// </summary>
   [Language.LocalizedProperty] public string StatusText => Runtime.IsInUse ? Language.LangService.Instance.GetValue("UiUsedByFlow") : Runtime.IsCancelling ? Language.LangService.Instance.GetValue("UiCancelling") : Runtime.Status switch
   {
      HardwareConnectionStatus.Connecting => Language.LangService.Instance.GetValue("UiConnecting"),
      HardwareConnectionStatus.Reconnecting => Language.LangService.Instance.GetValue("UiReconnecting"),
      HardwareConnectionStatus.Connected => Language.LangService.Instance.GetValue("UiConnected"),
      HardwareConnectionStatus.Disconnecting => Language.LangService.Instance.GetValue("UiDisconnecting2"),
      HardwareConnectionStatus.Failed => Language.LangService.Instance.GetValue("UiConnectionFailed"),
      _ => Language.LangService.Instance.GetValue("UiDisconnected")
   };
   /// <summary>
   /// 执行或显示模式文本。
   /// </summary>
   [Language.LocalizedProperty] public string ModeText => Modes.SingleOrDefault(mode => mode.Value == Draft.ConnectionMode)?.Title
      ?? Language.LangService.Instance.Format("Ui0UnsupportedByCurrentModel", HardwareConnectionRules.Title(Draft.ConnectionMode));
   /// <summary>
   /// 连接按钮文字。
   /// </summary>
   [Language.LocalizedProperty] public string ConnectText => Runtime.IsInUse ? Language.LangService.Instance.GetValue("UiUsedByFlow") : Runtime.IsCancelling ? Language.LangService.Instance.GetValue("UiCancelling") : Runtime.Status switch
   {
      HardwareConnectionStatus.Connected => Language.LangService.Instance.GetValue("UiDisconnect"),
      HardwareConnectionStatus.Reconnecting => Language.LangService.Instance.GetValue("UiDisconnect"),
      HardwareConnectionStatus.Connecting => Language.LangService.Instance.GetValue("UiCancelConnection"),
      HardwareConnectionStatus.Disconnecting => Language.LangService.Instance.GetValue("UiDisconnecting2"),
      _ when IsDirty => Language.LangService.Instance.GetValue("UiSaveAndConnect"),
      HardwareConnectionStatus.Failed => Language.LangService.Instance.GetValue("UiReconnect"),
      _ => Language.LangService.Instance.GetValue("UiConnectDevice")
   };
   /// <summary>
   /// 可选运行模式。
   /// </summary>
   public IReadOnlyList<HardwareChoice<HardwareConnectionMode>> Modes => HardwareConnectionRules.GetSupportedModes(Draft)
      .Select(mode => new HardwareChoice<HardwareConnectionMode>(mode,
         Draft.Kind == HardwareKind.MotionController ? "TCP/IP" : HardwareConnectionRules.Title(mode))).ToArray();

   /// <summary>
   /// 候选刷新时 WPF 会暂时清空选择；忽略 null，避免把清空动作当成用户选择。
   /// </summary>
   public HardwareConnectionMode? SelectedConnectionMode
   {
      get => HardwareConnectionRules.GetSupportedModes(Draft).Contains(Draft.ConnectionMode) ? Draft.ConnectionMode : null;
      set
      {
         if (value is { } mode && HardwareConnectionRules.GetSupportedModes(Draft).Contains(mode))
            Draft.ConnectionMode = mode;
      }
   }

   /// <summary>
   /// 标记已保存的状态。
   /// </summary>
   /// <param name="saved">已保存的状态。</param>
   public void MarkSaved(HardwareInfo saved)
   {
      _saved = saved.Copy();
      ReplaceDraft(saved.Copy());
   }

   /// <summary>
   /// 放弃当前修改并恢复已保存内容。
   /// </summary>
   public void Revert() => ReplaceDraft((_saved ?? _initial).Copy());
   /// <summary>
   /// 用新的设备配置替换当前编辑草稿。
   /// </summary>
   /// <param name="draft">未保存的编辑草稿。</param>
   private void ReplaceDraft(HardwareInfo draft)
   {
      Unsubscribe(_draft);
      _draft = draft;
      Subscribe(_draft);
      RaisePropertyChanged(nameof(Draft));
      RaisePropertyChanged(nameof(Modes));
      Notify();
   }
   /// <summary>
   /// 订阅当前对象所需的变化事件。
   /// </summary>
   /// <param name="info">描述信息。</param>
   private void Subscribe(HardwareInfo info)
   {
      foreach (var settings in Settings(info)) settings.PropertyChanged += OnEdited;
   }
   /// <summary>
   /// 取消当前对象的变化订阅。
   /// </summary>
   /// <param name="info">描述信息。</param>
   private void Unsubscribe(HardwareInfo info)
   {
      foreach (var settings in Settings(info)) settings.PropertyChanged -= OnEdited;
   }
   /// <summary>
   /// 枚举设备配置中需要观察的设置对象。
   /// </summary>
   /// <param name="info">描述信息。</param>
   /// <returns>需要观察修改的设备设置对象集合。</returns>
   private static IEnumerable<HardwareSettings> Settings(HardwareInfo info) =>
      new HardwareSettings[] { info, info.Lan, info.Serial, info.Gpib, info.Vxi, info.UsbTmc };
   /// <summary>
   /// 标记当前草稿已修改并刷新预览和命令状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
   private void OnEdited(object? sender, PropertyChangedEventArgs args)
   {
      Notify();
      if (Draft.HasTwoNetworkModules && args.PropertyName is nameof(LanHardwareSettings.IpAddress) or nameof(HardwareInfo.ConnectionMode))
         Draft.RefreshModuleAddressValidation();
      if (args.PropertyName is nameof(HardwareInfo.Model) or nameof(HardwareInfo.ModelId))
      { Ranges?.Reload(); RaisePropertyChanged(nameof(SelectedModel)); }
      if (args.PropertyName is nameof(HardwareInfo.Kind) or nameof(HardwareInfo.Model) or nameof(HardwareInfo.ModelId))
      {
         RaisePropertyChanged(nameof(Modes));
         RaisePropertyChanged(nameof(SelectedConnectionMode));
      }
   }
   /// <summary>
   /// 在设备运行状态变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="args">事件参数。</param>
   private void OnRuntimeChanged(object? sender, PropertyChangedEventArgs args) => Notify();
   /// <summary>
   /// 通知绑定目标刷新当前状态。
   /// </summary>
   private void Notify()
   {
      foreach (var property in new[] { nameof(IsDirty), nameof(HasSavedConfiguration), nameof(CanEdit),
         nameof(Connection), nameof(HasTwoNetworkModules), nameof(Endpoint), nameof(StatusText), nameof(IsFailed), nameof(ConnectText), nameof(ModeText),
         nameof(CanChooseModel), nameof(SelectedModel), nameof(SelectedSourceMeterModel), nameof(SelectedConnectionMode) })
         RaisePropertyChanged(property);
   }
   /// <summary>
   /// 释放当前实例使用的资源。
   /// </summary>
   public void Dispose()
   {
      Unsubscribe(_draft);
      Runtime.PropertyChanged -= OnRuntimeChanged;
      Ranges.Dispose();
   }
}
