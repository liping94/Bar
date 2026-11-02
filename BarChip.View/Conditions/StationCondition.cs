using BarChip.Flow.Configuration;
using BarChip.Flow.Operation;
using BarChip.View.Services.Evaluation;
using BarChip.Common.Models;
using BarChip.View.Models;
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

public class ProcessCondition
{
   /// <summary>
   /// 生产运行条件。
   /// </summary>
   public OperationCondition OperationCondition { get; set; } = new();

   /// <summary>
   /// 工位配置集合；反序列化时整体替换，不根据物理工位数量创建默认项。
   /// </summary>
   [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
   public ObservableCollection<StationCondition> StationConditions { get; set; } = new();

   // 在读取文件之后迁移，避免验证异常被文件读取器当作反序列化失败而吞掉。
   /// <summary>
   /// 规范化工位集合。
   /// </summary>
   public void NormalizeStations()
   {
      OperationCondition ??= new();
      OperationCondition.NormalizeMagazines();
      StationConditions ??= new();
      var ids = new HashSet<Guid>();
      foreach (var station in StationConditions)
      {
         if (station is null)
            throw new InvalidDataException(Language.LangService.Instance.GetValue("UiStationConfigurationContainsEmptyEntries"));
         if (station.Id != Guid.Empty && !ids.Add(station.Id))
            throw new InvalidDataException(Language.LangService.Instance.Format("UiDuplicateStationID0", station.Id));
      }
      for (var i = 0; i < StationConditions.Count; i++)
      {
         var station = StationConditions[i];
         if (station.Id == Guid.Empty)
         {
            do { station.Id = Guid.NewGuid(); } while (!ids.Add(station.Id));
         }
         station.Info ??= new StationInfo { Index = i };
         station.Info.Description ??= Language.LangService.Instance.Format("UiStation02", i + 1);
         station.Info.Prefix ??= "";
         PointSourceCatalogue.Validate(station);
         (station.Classification ??= new()).Normalize();
         (station.Qualification ??= new()).Normalize();
         station.TemperatureCondition ??= new();
         station.TemperatureCalibration ??= new();
         station.Calibration ??= new();
         station.Calibration.NormalizeWavelengthOffsets(station.SpectralCondition?.ConditionItems?.ToArray() ?? Array.Empty<ConditionBaseItem>());
      }
   }
}

public class StationCondition : BindableBase, Hardware.Abstractions.IStationHardwareBindings, IOperationStationSettings
{
   /// <summary>只在运行边界提供显示名称，不写入配置文件。</summary>
   string IOperationStationSettings.StationName
      => Info?.Description is { Length: > 0 } name ? name : Language.LangService.Instance.Format("UiStation0", Id);

   /// <summary>
   /// 工位的稳定标识。
   /// </summary>
   Guid Hardware.Abstractions.IStationHardwareBindings.StationId => Id;
   /// <summary>
   /// 工位中的设备绑定集合。
   /// </summary>
   IReadOnlyList<Hardware.Abstractions.StationDeviceBinding> Hardware.Abstractions.IStationHardwareBindings.DeviceBindings
      => Info?.DeviceBindings ?? new();

   /// <summary>
   /// 当前工位的流程图。
   /// </summary>
   public FlowConfiguration? FlowConfiguration { get; set; }

   /// <summary>
   /// 稳定标识。
   /// </summary>
   public Guid Id { get; set; }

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
   /// 计量点条件
   /// </summary>
   public Condition? MeteringCondition { get; set; } = new();

   /// <summary>
   /// 光谱测试条件
   /// </summary>
   [PointSource("osa", nameof(SpectralCondition.ConditionItems))]
   public SpectralCondition? SpectralCondition { get; set => SetProperty(ref field, value); } = new();

   /// <summary>
   /// Vf 电压计算条件，同时作为 vf 结果集合的配置点来源。
   /// </summary>
   [PointSource("vf", nameof(ConditionItem.ConditionItems))]
   public VoltageCondition? VoltageCondition
   {
      get;
      set => SetProperty(ref field, value);
   }

   /// <summary>
   /// Liv测试条件
   /// </summary>
   public LivCondition? LivCondition { get; set; } = new();

   /// <summary>
   /// Ea测试条件
   /// </summary>
   public EaCondition? EaCondition { get; set; } = new();

   /// <summary>
   /// 当前工位温度条件；旧文件缺失时使用默认设置。
   /// </summary>
   public TemperatureCondition TemperatureCondition { get; set; } = new();

   /// <summary>
   /// 温度校准配置。
   /// </summary>
   public TemperatureCalibrationCondition TemperatureCalibration { get; set; } = new();

   /// <summary>
   /// 随当前型号和工位保存的系统校准配置。
   /// </summary>
   public CalibrationCondition Calibration { get; set; } = new();
}
