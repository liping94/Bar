using BarChip.View.Services.Devices;
using BarChip.Flow.Runtime;
using AutoMapper;
using BarChip.View.Models;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using BarChip.Hardware.Abstractions;

namespace BarChip.View.ViewModels;

public partial class StationInfoViewModel(IMapper mapper) : BindableBase, IDialogResultable<StationInfoBase?>, IDisposable
{
   // 只有点击确定才返回草稿，关闭或取消时保持为空。
   /// <summary>
   /// 操作结果。
   /// </summary>
   public StationInfoBase? Result
   {
      get;
      set
      {
         if (ReferenceEquals(field, value)) return;
         CancelColor();
         SetProperty(ref field, value);
         RefreshLabelColor();
      }
   } = new();

   /// <summary>
   /// 关闭窗口的回调。
   /// </summary>
   public Action? CloseAction { get; set; }

   /// <summary>
   /// 分组集合。
   /// </summary>
   public ObservableCollection<StationDeviceGroupViewModel> Groups { get; } = new();
   /// <summary>优先显示已有绑定的类别，之后保留当前工位的类别选择。</summary>
   public StationDeviceGroupViewModel? SelectedDeviceGroup
   {
      get;
      set
      {
         if (ReferenceEquals(field, value)) return;
         DismissDevicePicker();
         SetProperty(ref field, value);
      }
   }

   internal void DismissDevicePicker()
   {
      if (SelectedDeviceGroup is { } selected) selected.IsAddingDevice = false;
   }
   /// <summary>
   /// 全部设备绑定。
   /// </summary>
   public IEnumerable<StationDeviceBindingViewModel> AllBindings => Groups.SelectMany(g => g.Bindings);
   public IReadOnlyList<StationSourceAssignmentViewModel> SourceAssignments { get; private set; } = [];
   private readonly ObservableCollection<StationSourceChoice> _sourceChoices = [new(null, null, null, null)];
   private HardwareService? _hardware;
   private Func<string, IReadOnlyList<string>> _references = _ => Array.Empty<string>();
   /// <summary>
   /// 错误说明。
   /// </summary>
   public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
   public event EventHandler? Changed;

   private StationInfoBase? _colorTarget;
   public bool CanChangeParticipation => !RunCoordinator.Shared.HasActiveRuns;

   private void RunActivityChanged(object? sender, EventArgs args)
   {
      var dispatcher = Application.Current?.Dispatcher;
      if (dispatcher is not null && !dispatcher.CheckAccess())
         dispatcher.BeginInvoke(new Action(() => RaisePropertyChanged(nameof(CanChangeParticipation))));
      else RaisePropertyChanged(nameof(CanChangeParticipation));
   }
   /// <summary>预设色选中项；自定义色不属于调色板时，不让列表的空选择覆盖配置。</summary>
   public string? SelectedPresetColor
   {
      get => StationLabelColors.Palette.FirstOrDefault(color => string.Equals(color, Result?.LabelColor, StringComparison.OrdinalIgnoreCase));
      set
      {
         if (Result is null || value is null || !StationLabelColors.Palette.Contains(value)) return;
         CancelColor();
         Result.LabelColor = value;
      }
   }

   /// <summary>颜色弹窗只编辑草稿，确认前不修改工位配置。</summary>
   public SolidColorBrush ColorDraft
   {
      get;
      set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(LabelColorPreviewBrush)); }
   } = Brushes.Transparent;

   public bool IsColorPickerOpen
   {
      get;
      set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(LabelColorPreviewBrush)); }
   }

   /// <summary>工位名称和自定义按钮共用当前颜色预览。</summary>
   public SolidColorBrush LabelColorPreviewBrush => IsColorPickerOpen && ColorDraft is { } draft
      ? new SolidColorBrush(Color.FromRgb(draft.Color.R, draft.Color.G, draft.Color.B))
      : new SolidColorBrush((Color)ColorConverter.ConvertFromString(
         PlotConfigurationRules.ValidColor(Result?.LabelColor) ? Result!.LabelColor : StationLabelColors.ForIndex(0)));

   private void RefreshLabelColor()
   {
      RaisePropertyChanged(nameof(SelectedPresetColor));
      RaisePropertyChanged(nameof(LabelColorPreviewBrush));
   }

   /// <summary>从当前工位颜色打开项目共用的颜色选择器。</summary>
   [RelayCommand]
   private void OpenColorPicker()
   {
      if (Result is null) return;
      CancelColor();
      _colorTarget = Result;
      ColorDraft = LabelColorPreviewBrush;
      IsColorPickerOpen = true;
   }

   /// <summary>确认时保存不透明 RGB，避免标签因透明度而变得不可见。</summary>
   [RelayCommand]
   private void ConfirmColor()
   {
      if (IsColorPickerOpen && _colorTarget is not null && ReferenceEquals(_colorTarget, Result) && ColorDraft is SolidColorBrush brush)
         _colorTarget.LabelColor = $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}";
      CancelColor();
   }

   /// <summary>取消或关闭浮层时丢弃临时颜色。</summary>
   [RelayCommand]
   private void CancelColor()
   {
      IsColorPickerOpen = false;
      _colorTarget = null;
   }

   /// <summary>
   /// 初始化当前对象的编辑或运行状态。
   /// </summary>
   /// <param name="draft">未保存的编辑草稿。</param>
   /// <param name="hardware">硬件访问服务。</param>
   /// <param name="references">可用引用集合或引用查询回调。</param>
   public void Initialize(StationInfoBase draft, HardwareService hardware, Func<string, IReadOnlyList<string>>? references = null)
   {
      Dispose();
      _hardware = hardware;
      Result = mapper.Map<StationInfoBase>(draft);
      WeakEventManager<RunCoordinator, EventArgs>.AddHandler(
         RunCoordinator.Shared, nameof(RunCoordinator.ActivityChanged), RunActivityChanged);
      _references = references ?? (_ => Array.Empty<string>());
      Groups.Clear();
      foreach (var kind in Enum.GetValues<HardwareKind>())
         Groups.Add(new(this, hardware, kind, Result.DeviceBindings));
      SourceAssignments = Enum.GetValues<StationSourceRole>().Select(role =>
         new StationSourceAssignmentViewModel(role, draft.SourceAssignments.FirstOrDefault(item => item.Role == role))).ToArray();
      RefreshSourceAssignments();
      RaisePropertyChanged(nameof(SourceAssignments));
      foreach (var assignment in SourceAssignments) assignment.PropertyChanged += AssignmentChanged;
      WeakEventManager<HardwareService, EventArgs>.AddHandler(hardware, nameof(hardware.CatalogChanged), HardwareCatalogChanged);
      SelectedDeviceGroup = Groups.FirstOrDefault(group => group.Bindings.Count > 0) ?? Groups.FirstOrDefault();
      Result.PropertyChanged += InputChanged;
      foreach (var group in Groups)
      {
         group.Bindings.CollectionChanged += BindingsChanged;
         foreach (var row in group.Bindings) row.PropertyChanged += InputChanged;
      }
      ErrorMessage = "";
   }

   private void InputChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (e.PropertyName is nameof(StationDeviceBindingViewModel.IsReplacing) or nameof(StationDeviceBindingViewModel.IsEditingDetails)) return;
      if (ReferenceEquals(sender, Result) && e.PropertyName == nameof(StationInfoBase.LabelColor)) RefreshLabelColor();
      if (sender is StationDeviceBindingViewModel &&
          e.PropertyName is nameof(StationDeviceBindingViewModel.Alias) or nameof(StationDeviceBindingViewModel.DeviceId))
         RefreshSourceAssignments();
      Changed?.Invoke(this, EventArgs.Empty);
   }

   private void BindingsChanged(object? sender, NotifyCollectionChangedEventArgs e)
   {
      if (e.OldItems is not null) foreach (StationDeviceBindingViewModel row in e.OldItems) row.PropertyChanged -= InputChanged;
      if (e.NewItems is not null) foreach (StationDeviceBindingViewModel row in e.NewItems) row.PropertyChanged += InputChanged;
      if (ReferenceEquals(sender, Groups.FirstOrDefault(group => group.Kind == HardwareKind.SourceMeter)?.Bindings))
         RefreshSourceAssignments();
      Changed?.Invoke(this, EventArgs.Empty);
   }

   private void AssignmentChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (e.PropertyName != nameof(StationSourceAssignmentViewModel.Assignment)) return;
      ErrorMessage = "";
      Changed?.Invoke(this, EventArgs.Empty);
   }

   private void HardwareCatalogChanged(object? sender, EventArgs e)
   {
      RefreshSourceAssignments();
      Changed?.Invoke(this, EventArgs.Empty);
   }

   private void RefreshSourceAssignments()
   {
      if (_hardware is not { } hardware) return;
      var group = Groups.First(item => item.Kind == HardwareKind.SourceMeter);
      var existing = _sourceChoices.Skip(1).ToDictionary(choice => choice.BindingId!.Value);
      var desired = group.Bindings.Select(row =>
      {
         var model = SourceRangeSelections.Model(hardware.Devices.FirstOrDefault(device => device.Id == row.DeviceId));
         return existing.TryGetValue(row.Id, out var choice) && choice.DeviceId == row.DeviceId
            && choice.Alias == row.Alias && choice.Model == model
            ? choice : new StationSourceChoice(row.Id, row.DeviceId, row.Alias, model);
      }).ToArray();

      // 逐项同步候选，让下拉框在新增或删除其他源表时保留原来的选中项。
      var retained = desired.ToHashSet();
      for (var index = _sourceChoices.Count - 1; index > 0; index--)
         if (!retained.Contains(_sourceChoices[index]))
            _sourceChoices.RemoveAt(index);
      for (var index = 0; index < desired.Length; index++)
      {
         var currentIndex = _sourceChoices.IndexOf(desired[index]);
         var targetIndex = index + 1;
         if (currentIndex < 0) _sourceChoices.Insert(targetIndex, desired[index]);
         else if (currentIndex != targetIndex) _sourceChoices.Move(currentIndex, targetIndex);
      }
      foreach (var assignment in SourceAssignments) assignment.RefreshSources(_sourceChoices);
   }

   private List<StationSourceAssignment> ReadSourceAssignments() =>
      SourceAssignments.Select(row => row.Assignment).OfType<StationSourceAssignment>().ToList();

   /// <summary>读取页面输入，不修改正在编辑的文本，也不关闭编辑器。</summary>
   internal StationInfoBase ReadDraft()
   {
      var draft = Result is null ? new StationInfoBase() : mapper.Map<StationInfoBase>(Result);
      draft.SourceAssignments = ReadSourceAssignments();
      draft.DeviceBindings = AllBindings.Select(row => row.ToBinding() with { Key = row.Key, Alias = row.Alias })
         .Concat(Result?.DeviceBindings.Where(b => !StationDeviceKeys.IsDeviceKind(b.Kind)) ?? Enumerable.Empty<StationDeviceBinding>()).ToList();
      return draft;
   }

   internal void AcceptChanges(StationInfoBase info)
   {
      // 保留绑定对象和事件订阅，确认时由映射器同步全部配置。
      mapper.Map(info, Result!);
      foreach (var row in AllBindings)
      {
         var binding = info.DeviceBindings.Single(b => b.Id == row.Id);
         row.Key = binding.Key; row.Alias = binding.Alias; row.OriginalKey = binding.Key;
      }
   }

   /// <summary>
   /// 获取当前设备被工位引用的信息。
   /// </summary>
   /// <param name="key">用于查找或绑定的键。</param>
   /// <returns>当前设备被其他工位引用的说明。</returns>
   internal IReadOnlyList<string> References(string key) => _references(key.Trim());
   /// <summary>
   /// 显示当前操作的错误信息。
   /// </summary>
   /// <param name="message">提示或日志消息。</param>
   internal void ReportError(string message) => ErrorMessage = message;


   /// <summary>
   /// 取消工位编辑、释放订阅并关闭对话框。
   /// </summary>
   [RelayCommand]
   private void Close()
   {
      Dispose();
      Result = null;
      CloseAction?.Invoke();
   }

   /// <summary>
   /// 确认当前输入并关闭对话框。
   /// </summary>
   [RelayCommand]
   private void Sure()
   {
      if (!TryGetResult(out var info)) return;
      AcceptChanges(info!);
      Dispose();
      CloseAction?.Invoke();
   }

   /// <summary>页面编辑和原对话框共用同一套工位及设备校验。</summary>
   internal bool TryGetResult(out StationInfoBase? info)
   {
      info = null;
      if (string.IsNullOrWhiteSpace(Result?.Description) || Result.Index < 0)
      {
         ErrorMessage = Language.LangService.Instance.GetValue("UiEnterAStationNameAndValidIndex");
         return false;
      }
      try
      {
         var routeError = AllBindings.Select(row => row.RouteError).FirstOrDefault(error => error.Length != 0);
         if (routeError is not null) throw new ArgumentException(routeError);
         var bindings = AllBindings.Select(b => b.ToBinding()).ToList();
         StationDeviceKeys.Validate(bindings);
         if (Result.DeviceBindings.Any(b => !StationDeviceKeys.IsDeviceKind(b.Kind))) throw new ArgumentException(Language.LangService.Instance.GetValue("UiConfigurationContainsAnUnknownDeviceTypeRepairItBefore"));
         var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
         foreach (var row in AllBindings)
         {
            if (string.IsNullOrWhiteSpace(row.Alias) || !aliases.Add(row.Alias.Trim())) throw new ArgumentException(Language.LangService.Instance.GetValue("UiDisplayAliasIsRequiredAndMustBeUniqueWithin"));
            if (row.Picker.Selected.IsMissing) throw new ArgumentException(Language.LangService.Instance.Format("UiTheOriginalDeviceForKey0HasBeenRemoved", row.Key));
            if (row.Key.Trim() != row.OriginalKey.Trim() && References(row.OriginalKey) is { Count: > 0 } used)
               throw new ArgumentException(Language.LangService.Instance.Format("UiKey0IsUsedBy1UpdateTheCalling", row.OriginalKey, string.Join("、", used)));
         }
         if (SourceAssignments.FirstOrDefault(row => row.NeedsChannel) is { } incomplete)
            throw new ArgumentException(Language.LangService.Instance.Format("UiStationSourceSelectChannelFor", incomplete.Title));
         info = mapper.Map<StationInfoBase>(Result);
         info.Description = Result.Description.Trim();
         info.Prefix = Result.Prefix?.Trim() ?? "";
         info.DeviceBindings = bindings;
         info.SourceAssignments = ReadSourceAssignments();
      }
      catch (ArgumentException ex) { ErrorMessage = ex.Message; return false; }
      ErrorMessage = "";
      return true;
   }

   /// <summary>
   /// 释放当前实例使用的资源。
   /// </summary>
   public void Dispose()
   {
      CancelColor();
      DismissDevicePicker();
      WeakEventManager<RunCoordinator, EventArgs>.RemoveHandler(
         RunCoordinator.Shared, nameof(RunCoordinator.ActivityChanged), RunActivityChanged);
      if (Result is not null) Result.PropertyChanged -= InputChanged;
      if (_hardware is { } hardware)
         WeakEventManager<HardwareService, EventArgs>.RemoveHandler(hardware, nameof(hardware.CatalogChanged), HardwareCatalogChanged);
      _hardware = null;
      foreach (var assignment in SourceAssignments) assignment.PropertyChanged -= AssignmentChanged;
      foreach (var group in Groups)
      {
         group.Bindings.CollectionChanged -= BindingsChanged;
         foreach (var row in group.Bindings) row.PropertyChanged -= InputChanged;
         group.Dispose();
      }
   }

}
