using BarChip.Flow.Configuration;
using BarChip.Flow.Operation;
using BarChip.Flow.Preflight;
using BarChip.Flow.Runtime;
using BarChip.View.Services.Evaluation;
using BarChip.Common.Models;
using BarChip.View.Models;
using BarChip.View.Models.Operation;
using Newtonsoft.Json;
using Prism.Mvvm;
using System.Collections.ObjectModel;
using System.IO;

namespace BarChip.View.Conditions;

public class ConditionBase : BindableBase
{
   /// <summary>
   /// 参数分档规格条件
   /// </summary>
   public Classification? Classification { get; set; } = new();

   /// <summary>
   /// 合格参数条件
   /// </summary>
   public Qualification? Qualification { get; set; } = new();
}

public class ProcessCondition : ITestPlanSettings, IMachineTestConfiguration, IDataStorageConfiguration
{
   /// <summary>启动预检图随当前测试计划保存一次。</summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public FlowConfiguration PreflightFlow { get; set; } = ProductionPreflight.CreateDefault();

   /// <summary>
   /// 生产运行条件。
   /// </summary>
   public OperationCondition OperationCondition { get; set; } = new();

   /// <summary>测试记录列布局。空值使用默认公共列。</summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace, NullValueHandling = NullValueHandling.Ignore)]
   public OperationResultLayout? ResultColumnLayout { get; internal set; }

   /// <summary>当前测试计划的公共测试参数。</summary>
   [JsonProperty(Required = Required.DisallowNull)]
   public CommonTestSettings CommonTestSettings { get; set; } = new();

   // Bar 的 Chip 数沿用当前料盒规格，存储和运行均从同一来源取值。
   int ITestPlanSettings.ChipsPerBar => OperationCondition.SelectedMagazine.ChipsPerBar;

   /// <summary>宿主启动流程时填入已保存的机台设置。</summary>
   [JsonIgnore]
   public MachineTestSettings MachineTestSettings { get; internal set; } = new();

   /// <summary>宿主启动流程时填入已保存的数据存储设置（含自定义路径模板）。</summary>
   [JsonIgnore]
   public DataStorageSettings DataStorageSettings { get; internal set; } = new();

   /// <summary>
   /// 工位配置集合；反序列化时整体替换，不根据物理工位数量创建默认项。
   /// </summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public ObservableCollection<StationCondition> StationConditions { get; set; } = new();

   [JsonIgnore]
   public IEnumerable<StationCondition> EnabledStations => StationConditions.Where(station => station.Info?.IsEnabled == true);

   // 在读取文件后验证配置，保留具体错误，避免回退为空参数。
   /// <summary>
   /// 规范化工位集合。
   /// </summary>
   public void NormalizeStations()
   {
      OperationCondition ??= new();
      PreflightFlow ??= ProductionPreflight.CreateDefault();
      OperationCondition.NormalizeMagazines();
      ResultColumnLayout = ResultColumnLayout?.Normalize();
      ValidateCommonTestSettings();
      StationConditions ??= new();
      var ids = new HashSet<Guid>();
      foreach (var station in StationConditions)
      {
         if (station is null)
            throw new InvalidDataException(Language.LangService.Instance.GetValue("UiStationConfigurationContainsEmptyEntries"));
         if (station.Id == Guid.Empty) throw new InvalidDataException("工位 ID 不能为空，请使用新的配置结构。");
         if (!ids.Add(station.Id))
            throw new InvalidDataException(Language.LangService.Instance.Format("UiDuplicateStationID0", station.Id));
      }
      for (var i = 0; i < StationConditions.Count; i++)
      {
         var station = StationConditions[i];
         station.Info ??= new StationInfo { Index = i };
         station.Info.Description ??= Language.LangService.Instance.Format("UiStation02", i + 1);
         station.Info.Prefix ??= "";
         station.ValidateConditionCollections();
         PointSourceCatalogue.Validate(station);
         (station.Classification ??= new()).Normalize();
         (station.Qualification ??= new()).Normalize();
         station.TemperatureCondition ??= new();
         station.TemperatureCalibration ??= new();
         station.Calibration ??= new();
      }
   }

   internal void ValidateCommonTestSettings()
   {
      if (CommonTestSettings.GetValidationErrors().FirstOrDefault().MessageKey is not { } key) return;
      var language = Language.LangService.Instance;
      throw new InvalidDataException($"{language.GetValue("TsvMenuOther")} · {language.GetValue(key)}");
   }
}

public class StationCondition : StationTestSettings, IOperationStationSettings
{
   StationTestSettings IOperationStationSettings.TestSettings => this;

   /// <summary>只在运行边界提供显示名称，不写入配置文件。</summary>
   string IStationRuntimeSettings.StationName
      => Info?.Description is { Length: > 0 } name ? name : Language.LangService.Instance.Format("UiStation0", Id);

   string IStationRuntimeSettings.StationPrefix => Info?.Prefix ?? "";

   /// <summary>
   /// 工位的稳定标识。
   /// </summary>
   Guid Hardware.Abstractions.IStationHardwareBindings.StationId => Id;
   /// <summary>
   /// 工位中的设备绑定集合。
   /// </summary>
   IReadOnlyList<Hardware.Abstractions.StationDeviceBinding> Hardware.Abstractions.IStationHardwareBindings.DeviceBindings
      => Info?.DeviceBindings ?? new();

   IReadOnlyList<Hardware.Abstractions.StationSourceAssignment> Hardware.Abstractions.IStationHardwareBindings.SourceAssignments
      => Info?.SourceAssignments ?? [];

   /// <summary>
   /// 当前工位的流程图。
   /// </summary>
   public FlowConfiguration? FlowConfiguration
   {
      get;
      set
      {
         if (SetProperty(ref field, value)) NotifyFlowNodesChanged();
      }
   }

   internal void NotifyFlowNodesChanged() => RaisePropertyChanged(nameof(LivResultPoints));

   protected override PointConditionBase[] GetLivResultPoints() => FlowConfiguration?.Nodes
      ?.Where(node => node is { Kind: FlowNodeKind.Action }
         && FlowActionMetadataIndex.MatchesResultPointSource(node.GetActionId(), LivScanResult.SourceId)
         && node.IsEnabled())
      .Select(node => new PointConditionBase { PointId = node.Id, Name = node.Name })
      .ToArray() ?? [];

   /// <summary>
   /// 稳定标识。
   /// </summary>
   public Guid Id { get; set; } = Guid.NewGuid();

   /// <summary>
   /// 当前工位的属性启用状态及十档范围，由测试参数统一保存。
   /// </summary>
   public Classification Classification { get; set; } = new();

   /// <summary>
   /// 当前工位的合格条件；与分档各自维护可选属性和判断行。
   /// </summary>
   public Qualification Qualification { get; set; } = new();
   /// <summary>
   /// 验证当前工位的合格条件并创建独立判定计划。
   /// </summary>
   /// <returns>包含当前启用规则的合格判定计划。</returns>
   public QualificationEvaluationPlan CreateQualificationPlan()
      => QualificationService.CreatePlan(this);
   /// <summary>
   /// 验证当前工位的分档规则并创建独立分档计划。
   /// </summary>
   /// <returns>包含当前启用规则的参数分档计划。</returns>
   public GradeEvaluationPlan CreateGradePlan()
      => ClassificationService.CreatePlan(this);

   /// <summary>
   /// 描述信息。
   /// </summary>
   public StationInfo? Info { get; set; }

   /// <summary>
   /// 温度显示样式只由界面保存，不参与设备测试参数。
   /// </summary>
   public TemperatureDisplaySettings TemperatureDisplaySettings { get; set; } = new();

}
