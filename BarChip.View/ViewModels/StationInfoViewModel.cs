
using BarChip.View.Models;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using BarChip.Hardware.Abstractions;

namespace BarChip.View.ViewModels;

public partial class StationInfoViewModel : BindableBase, IDialogResultable<StationInfoBase?>, IDisposable
{
   // 只有点击确定才返回草稿，关闭或取消时保持为空。
   /// <summary>
   /// 操作结果。
   /// </summary>
   public StationInfoBase? Result
   {
      get;
      set => SetProperty(ref field, value);
   } = new();

   /// <summary>
   /// 关闭窗口的回调。
   /// </summary>
   public Action? CloseAction { get; set; }

   /// <summary>
   /// 分组集合。
   /// </summary>
   public ObservableCollection<StationDeviceGroupViewModel> Groups { get; } = new();
   /// <summary>
   /// 全部设备绑定。
   /// </summary>
   public IEnumerable<StationDeviceBindingViewModel> AllBindings => Groups.SelectMany(g => g.Bindings);
   private Func<string, IReadOnlyList<string>> _references = _ => Array.Empty<string>();
   /// <summary>
   /// 错误说明。
   /// </summary>
   public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";
   public event EventHandler? Changed;

   /// <summary>
   /// 初始化当前对象的编辑或运行状态。
   /// </summary>
   /// <param name="draft">未保存的编辑草稿。</param>
   /// <param name="hardware">硬件访问服务。</param>
   /// <param name="references">可用引用集合或引用查询回调。</param>
   public void Initialize(StationInfoBase draft, HardwareService hardware, Func<string, IReadOnlyList<string>>? references = null)
   {
      Dispose();
      Result = new StationInfoBase { Description = draft.Description, Prefix = draft.Prefix, Index = draft.Index, DeviceBindings = draft.DeviceBindings.ToList() };
      _references = references ?? (_ => Array.Empty<string>());
      Groups.Clear();
      foreach (var kind in new[] { HardwareKind.SourceMeter, HardwareKind.Spectrometer, HardwareKind.MotionController })
         Groups.Add(new(this, hardware, kind, Result.DeviceBindings));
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
      if (e.PropertyName is nameof(StationDeviceBindingViewModel.IsReplacing)) return;
      Changed?.Invoke(this, EventArgs.Empty);
   }

   private void BindingsChanged(object? sender, NotifyCollectionChangedEventArgs e)
   {
      if (e.OldItems is not null) foreach (StationDeviceBindingViewModel row in e.OldItems) row.PropertyChanged -= InputChanged;
      if (e.NewItems is not null) foreach (StationDeviceBindingViewModel row in e.NewItems) row.PropertyChanged += InputChanged;
      Changed?.Invoke(this, EventArgs.Empty);
   }

   /// <summary>读取页面输入，不修改正在编辑的文本，也不关闭编辑器。</summary>
   internal StationInfoBase ReadDraft() => new()
   {
      Description = Result?.Description, Prefix = Result?.Prefix, Index = Result?.Index ?? 0,
      DeviceBindings = AllBindings.Select(row => row.ToBinding() with { Key = row.Key, Alias = row.Alias })
         .Concat(Result?.DeviceBindings.Where(b => !StationDeviceKeys.IsDeviceKind(b.Kind)) ?? Enumerable.Empty<StationDeviceBinding>()).ToList()
   };

   internal void AcceptChanges(StationInfoBase info)
   {
      Result!.Description = info.Description; Result.Prefix = info.Prefix;
      Result.DeviceBindings = info.DeviceBindings.ToList();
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
         ErrorMessage = BarChip.Language.LangService.Instance.GetValue("UiEnterAStationNameAndValidIndex");
         return false;
      }
      try
      {
         var bindings = AllBindings.Select(b => b.ToBinding()).ToList();
         StationDeviceKeys.Validate(bindings);
         if (Result.DeviceBindings.Any(b => !StationDeviceKeys.IsDeviceKind(b.Kind))) throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiConfigurationContainsAnUnknownDeviceTypeRepairItBefore"));
         var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
         foreach (var row in AllBindings)
         {
            if (string.IsNullOrWhiteSpace(row.Alias) || !aliases.Add(row.Alias.Trim())) throw new ArgumentException(BarChip.Language.LangService.Instance.GetValue("UiDisplayAliasIsRequiredAndMustBeUniqueWithin"));
            if (row.Picker.Selected.IsMissing) throw new ArgumentException(BarChip.Language.LangService.Instance.Format("UiTheOriginalDeviceForKey0HasBeenRemoved", row.Key));
            if (row.Key.Trim() != row.OriginalKey.Trim() && References(row.OriginalKey) is { Count: > 0 } used)
               throw new ArgumentException(BarChip.Language.LangService.Instance.Format("UiKey0IsUsedBy1UpdateTheCalling", row.OriginalKey, string.Join("、", used)));
         }
         info = new() { Description = Result.Description.Trim(), Prefix = Result.Prefix?.Trim() ?? "", Index = Result.Index, DeviceBindings = bindings };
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
      if (Result is not null) Result.PropertyChanged -= InputChanged;
      foreach (var group in Groups)
      {
         group.Bindings.CollectionChanged -= BindingsChanged;
         foreach (var row in group.Bindings) row.PropertyChanged -= InputChanged;
         group.Dispose();
      }
   }

}
