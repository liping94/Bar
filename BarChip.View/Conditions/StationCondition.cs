using Newtonsoft.Json;
using System.Collections.ObjectModel;
using System.IO;
using BarChip.View.Models;
using Prism.Mvvm;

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
            throw new InvalidDataException("工位配置中存在空项。");
         if (station.Id != Guid.Empty && !ids.Add(station.Id))
            throw new InvalidDataException($"工位 ID 重复：{station.Id}。");
      }
      for (var i = 0; i < StationConditions.Count; i++)
      {
         var station = StationConditions[i];
         if (station.Id == Guid.Empty)
         {
            do { station.Id = Guid.NewGuid(); } while (!ids.Add(station.Id));
         }
         station.Info ??= new StationInfo { Index = i };
         station.Info.Description ??= $"工位{i + 1}";
         station.Info.Prefix ??= "";
         station.SpectralCondition?.NormalizePointIds();
         (station.Classification ??= new()).Normalize();
         (station.Qualification ??= new()).Normalize();
         station.TemperatureCondition ??= new();
         station.TemperatureCalibration ??= new();
         station.Calibration ??= new();
         station.Calibration.NormalizeWavelengthOffsets(station.SpectralCondition?.ConditionItems?.ToArray() ?? Array.Empty<BarChip.Common.Models.ConditionBaseItem>());
      }
   }
}

public class StationCondition : BarChip.Hardware.Abstractions.IStationHardwareBindings, BarChip.Common.Models.IResultEvaluationSettings
{
   /// <summary>
   /// 工位的稳定标识。
   /// </summary>
   Guid BarChip.Hardware.Abstractions.IStationHardwareBindings.StationId => Id;
   /// <summary>
   /// 源表设备标识。
   /// </summary>
   Guid? BarChip.Hardware.Abstractions.IStationHardwareBindings.SourceMeterId => Info?.SourceMeterId;
   /// <summary>
   /// 光谱仪设备标识。
   /// </summary>
   Guid? BarChip.Hardware.Abstractions.IStationHardwareBindings.SpectrometerId => Info?.SpectrometerId;
   /// <summary>
   /// 运动控制器设备标识。
   /// </summary>
   Guid? BarChip.Hardware.Abstractions.IStationHardwareBindings.MotionControllerId => Info?.MotionControllerId;
   /// <summary>
   /// 工位中的设备绑定集合。
   /// </summary>
   IReadOnlyList<BarChip.Hardware.Abstractions.StationDeviceBinding> BarChip.Hardware.Abstractions.IStationHardwareBindings.DeviceBindings
      => Info?.DeviceBindings ?? new();

   /// <summary>
   /// 当前工位的流程图；旧参数文件没有此字段时按空流程处理。
   /// </summary>
   public BarChip.Flow.FlowConfiguration? FlowConfiguration { get; set; }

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
   public BarChip.Common.Models.QualificationEvaluationPlan CreateQualificationPlan()
      => Services.QualificationService.CreatePlan(this);
   /// <summary>
   /// 验证当前工位的分档规则并创建独立分档计划。
   /// </summary>
   /// <returns>包含当前启用规则的参数分档计划。</returns>
   public BarChip.Common.Models.GradeEvaluationPlan CreateGradePlan()
      => Services.ClassificationService.CreatePlan(this);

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
   public SpectralCondition? SpectralCondition { get; set; } = new();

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
