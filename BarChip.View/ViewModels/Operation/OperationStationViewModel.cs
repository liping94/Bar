using BarChip.Common.Serialization;
using BarChip.Flow.Metadata;
using BarChip.View.Services.Operation;
using BarChip.View.Services.Plots;
using System.Collections.ObjectModel;
using BarChip.View.Conditions;
using BarChip.View.Enums;
using CommunityToolkit.Mvvm.Input;

namespace BarChip.View.ViewModels.Operation;

public sealed class OperationStationViewModel : Share.Localization.LocalizedBindableBase
{
   private readonly OperationViewModel _owner;
   /// <summary>
   /// 初始化 OperationStationViewModel 实例。
   /// </summary>
   /// <param name="model">型号或编辑模型。</param>
   /// <param name="owner">所属对象。</param>
   public OperationStationViewModel(StationCondition model, OperationViewModel owner)
   {
      Model = model;
      _owner = owner;
      Temperature = new(owner.UiDispatcher);
      StartCommand = new AsyncRelayCommand(() => owner.StartStationAsync(this), () => owner.CanStartStation(this));
      RetestCommand = new AsyncRelayCommand(() => owner.RetestStationAsync(this), () => owner.CanRetestStation(this));
      PauseCommand = new RelayCommand(() => owner.PauseStation(this), () => owner.CanPauseStation(this));
      ResumeCommand = new RelayCommand(() => owner.ResumeStation(this), () => owner.CanResumeStation(this));
      StopCommand = new RelayCommand(() => owner.StopStation(this), () => owner.CanStopStation(this));
      Synchronize();
   }

   /// <summary>
   /// 曲线类型配置。
   /// </summary>
   public PlotTypeConfigurationService PlotTypes => _owner.GetPlotTypes(Id);
   /// <summary>
   /// 型号或编辑模型。
   /// </summary>
   public StationCondition Model { get; }
   /// <summary>
   /// 温度条件。
   /// </summary>
   public StationTemperatureViewModel Temperature { get; }
   /// <summary>
   /// 稳定标识。
   /// </summary>
   public Guid Id => Model.Id;
   /// <summary>
   /// 名称。
   /// </summary>
   [Language.LocalizedProperty] public string Name => string.IsNullOrWhiteSpace(Model.Info?.Description) ? Language.LangService.Instance.Format("UiStation0", Model.Info?.Index + 1) : Model.Info.Description;
   /// <summary>工位卡片和所属图表共用的名称标签颜色。</summary>
   public string LabelColor => Model.Info?.LabelColor ?? Models.StationLabelColors.ForIndex(0);
   /// <summary>
   /// 数值或序号。
   /// </summary>
   public string Number => $"{Model.Info?.Index + 1:00}";
   /// <summary>
   /// 设备集合。
   /// </summary>
   public string Devices { get; internal set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 运行状态。
   /// </summary>
   public OperationState State
   {
      get;
      internal set
      {
         if (!SetProperty(ref field, value)) return;
         RaisePropertyChanged(nameof(StatusText)); RaisePropertyChanged(nameof(IsBusy)); RefreshCommands();
      }
   }
   /// <summary>
   /// 状态说明文本。
   /// </summary>
   [Language.LocalizedProperty] public string StatusText => State switch
   {
      OperationState.EndedEarly => "提前结束",
      OperationState.Running => Language.LangService.Instance.GetValue("UiTesting"), OperationState.Paused => Language.LangService.Instance.GetValue("UiPaused"), OperationState.Stopping => Language.LangService.Instance.GetValue("UiStopping"),
      OperationState.Completed => Language.LangService.Instance.GetValue("UiCompleted2"), OperationState.Interrupted => Language.LangService.Instance.GetValue("UiInterrupted"), OperationState.Failed => Language.LangService.Instance.GetValue("UiFault"),
      OperationState.Queued => Language.LangService.Instance.GetValue("UiWaiting"), _ => Language.LangService.Instance.GetValue("UiIdle")
   };
   /// <summary>
   /// 是否正在执行操作。
   /// </summary>
   public bool IsBusy => State is OperationState.Running or OperationState.Paused or OperationState.Stopping or OperationState.Queued;
   /// <summary>
   /// 当前执行步骤。
   /// </summary>
   public string CurrentStep { get; internal set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// Bar 记录文本。
   /// </summary>
   public string BarText { get; internal set => SetProperty(ref field, value); } = "—";
   /// <summary>
   /// 芯片编号。
   /// </summary>
   public int ChipNumber { get; internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(Progress)); } }
   /// <summary>
   /// 芯片数量。
   /// </summary>
   public int ChipCount { get; internal set { if (SetProperty(ref field, value)) RaisePropertyChanged(nameof(Progress)); } }
   /// <summary>
   /// 执行进度。
   /// </summary>
   public double Progress => ChipCount == 0 ? 0 : (double)ChipNumber / ChipCount * 100;
   /// <summary>
   /// 待处理内容数量。
   /// </summary>
   public int PendingCount { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 待执行测试的 Bar 集合。
   /// </summary>
   public string PendingBars { get; internal set => SetProperty(ref field, value); } = "";
   /// <summary>
   /// 测试记录数量。
   /// </summary>
   public int RecordCount { get; internal set => SetProperty(ref field, value); }
   /// <summary>
   /// 良率。
   /// </summary>
   public string Yield { get; internal set => SetProperty(ref field, value); } = "—";
   /// <summary>
   /// 是否固定显示当前工位。
   /// </summary>
   public bool IsPinned { get; set => SetProperty(ref field, value); }
   /// <summary>
   /// 图表集合。
   /// </summary>
   public ObservableCollection<OperationChartViewModel> Charts { get; } = new();
   /// <summary>
   /// 起始值命令。
   /// </summary>
   public IAsyncRelayCommand StartCommand { get; }
   /// <summary>
   /// 复测操作命令。
   /// </summary>
   public IAsyncRelayCommand RetestCommand { get; }
   /// <summary>
   /// 暂停命令。
   /// </summary>
   public IRelayCommand PauseCommand { get; }
   /// <summary>
   /// 恢复运行命令。
   /// </summary>
   public IRelayCommand ResumeCommand { get; }
   /// <summary>
   /// 停止运行命令。
   /// </summary>
   public IRelayCommand StopCommand { get; }
   /// <summary>
   /// 刷新命令可执行状态。
   /// </summary>
   public void RefreshCommands()
   {
      StartCommand.NotifyCanExecuteChanged(); RetestCommand.NotifyCanExecuteChanged(); PauseCommand.NotifyCanExecuteChanged();
      ResumeCommand.NotifyCanExecuteChanged(); StopCommand.NotifyCanExecuteChanged();
   }
   /// <summary>
   /// 同步配置与当前来源的有效状态。
   /// </summary>
   public void Synchronize()
   {
      Temperature.Synchronize(Model.TemperatureCondition ??= new());
      RaisePropertyChanged(nameof(Name)); RaisePropertyChanged(nameof(Number));
      RaisePropertyChanged(nameof(LabelColor));
      var definitions = OperationChartInstances.Create(Model, PlotTypes.GetAll(), PlotTypes.ActionCatalog, PlotTypes);
      var previous = Charts.ToDictionary(c => c.Key);
      Charts.Clear();
      foreach (var chart in definitions)
      {
         if (previous.TryGetValue(chart.Key, out var existing))
         {
            if (existing.Title == chart.Title && existing.StationName == chart.StationName && existing.Subtitle == chart.Subtitle
                && existing.XLabel == chart.XLabel && existing.YLabel == chart.YLabel)
            {
               existing.PlotConfigId = chart.PlotConfigId;
               existing.ConfigurationSnapshot = chart.ConfigurationSnapshot;
               existing.ComparisonEnabled = chart.ComparisonEnabled;
               existing.ComparisonName = chart.ComparisonName;
               existing.StationLabelColor = chart.StationLabelColor;
               Charts.Add(existing);
               continue;
            }
            chart.Series = existing.Series;
            chart.IsMeasurementComplete = existing.IsMeasurementComplete;
         }
         Charts.Add(chart);
      }
   }
}
