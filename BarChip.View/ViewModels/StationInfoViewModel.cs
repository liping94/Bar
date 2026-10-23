
using BarChip.View.Models;
using BarChip.View.Services;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Tools.Extension;
using Prism.Mvvm;
using System.Collections.ObjectModel;
using BarChip.Hardware.Abstractions;

namespace BarChip.View.ViewModels;

public partial class StationInfoViewModel : BindableBase, IDialogResultable<StationInfoBase?>, IDisposable
{
   // 只有点击确定才返回草稿，关闭或取消时保持为空。
   public StationInfoBase? Result
   {
      get;
      set => SetProperty(ref field, value);
   } = new();

   public Action? CloseAction { get; set; }

   public ObservableCollection<StationDeviceGroupViewModel> Groups { get; } = new();
   public IEnumerable<StationDeviceBindingViewModel> AllBindings => Groups.SelectMany(g => g.Bindings);
   private Func<string, IReadOnlyList<string>> _references = _ => Array.Empty<string>();
   public string ErrorMessage { get; private set => SetProperty(ref field, value); } = "";

   public void Initialize(StationInfoBase draft, HardwareService hardware, Func<string, IReadOnlyList<string>>? references = null)
   {
      Dispose();
      Result = new StationInfoBase { Description = draft.Description, Prefix = draft.Prefix, Index = draft.Index, DeviceBindings = draft.DeviceBindings.ToList() };
      _references = references ?? (_ => Array.Empty<string>());
      Groups.Clear();
      foreach (var kind in new[] { HardwareKind.SourceMeter, HardwareKind.Spectrometer, HardwareKind.MotionController })
         Groups.Add(new(this, hardware, kind, Result.DeviceBindings));
      ErrorMessage = "";
   }

   internal IReadOnlyList<string> References(string key) => _references(key.Trim());
   internal void ReportError(string message) => ErrorMessage = message;


   [RelayCommand]
   private void Close()
   {
      Result = null;
      Dispose();
      CloseAction?.Invoke();
   }

   [RelayCommand]
   private void Sure()
   {
      if (string.IsNullOrWhiteSpace(Result?.Description) || Result.Index < 0)
      {
         ErrorMessage = "请填写工位名称和有效索引。";
         return;
      }
      try
      {
         var bindings = AllBindings.Select(b => b.ToBinding()).ToList();
         StationDeviceKeys.Validate(bindings);
         if (Result.DeviceBindings.Any(b => !StationDeviceKeys.IsDeviceKind(b.Kind))) throw new ArgumentException("现有配置包含未知设备类型，请修复配置。");
         var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
         foreach (var row in AllBindings)
         {
            if (string.IsNullOrWhiteSpace(row.Alias) || !aliases.Add(row.Alias.Trim())) throw new ArgumentException("显示别名不能为空或在工位内重复。");
            if (row.Picker.Selected.IsMissing) throw new ArgumentException($"Key“{row.Key}”的原设备已移除，请替换实际设备。");
            if (row.Key.Trim() != row.OriginalKey.Trim() && References(row.OriginalKey) is { Count: > 0 } used)
               throw new ArgumentException($"Key“{row.OriginalKey}”正被 {string.Join("、", used)} 使用，不能直接改名；请先同步调整调用代码。");
         }
         Result.DeviceBindings = bindings;
      }
      catch (ArgumentException ex) { ErrorMessage = ex.Message; return; }
      Result.Description = Result.Description.Trim();
      Result.Prefix = Result.Prefix?.Trim() ?? "";
      Dispose();
      CloseAction?.Invoke();
   }

   public void Dispose()
   {
      foreach (var group in Groups) group.Dispose();
   }

}
