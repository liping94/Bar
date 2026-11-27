using Newtonsoft.Json;

namespace BarChip.Common.Models.Conditions;

public enum EaPointKind { Po, Ipd, Cur, Vm, Vx, Er, Pg, Rs, Dex, Dem }

/// <summary>首末交点按采样顺序确定。多交点时也可要求唯一。</summary>
public enum EaCrossing { Unique, First, Last }

/// <summary>EA 测点的身份和工艺设定。索引由工位集合中的位置决定。</summary>
public sealed class EaPointCondition : PointConditionBase
{
   private bool _enabled = true;

   public EaPointKind Kind { get; set; }
   public bool Enabled { get => CanEnable && _enabled; set => _enabled = value; }
   public double Voltage { get; set; }
   public double Target { get; set; }
   public EaCrossing Crossing { get; set; }
   public Guid? ReferenceId { get; set; }
   public Guid? OtherPointId { get; set; }
   public double StartVoltage { get; set; }
   public double EndVoltage { get; set; }
   public double DeltaVoltage { get; set; }

   [JsonIgnore] public bool CanEnable => Kind is not (EaPointKind.Rs or EaPointKind.Dex);
   [JsonIgnore] public bool UsesVoltage => Kind is EaPointKind.Po or EaPointKind.Ipd or EaPointKind.Cur or EaPointKind.Rs or EaPointKind.Dex;
   [JsonIgnore] public bool UsesTarget => Kind is EaPointKind.Vm or EaPointKind.Vx;
   [JsonIgnore] public bool UsesReference => Kind is EaPointKind.Vx or EaPointKind.Er or EaPointKind.Pg;
   [JsonIgnore] public bool UsesPair => Kind is EaPointKind.Er or EaPointKind.Pg;

   public bool ShouldSerializeVoltage() => UsesVoltage;
   public bool ShouldSerializeTarget() => UsesTarget;
   public bool ShouldSerializeCrossing() => UsesTarget;
   public bool ShouldSerializeReferenceId() => UsesReference;
   public bool ShouldSerializeOtherPointId() => UsesPair;
   public bool ShouldSerializeStartVoltage() => Kind == EaPointKind.Dem;
   public bool ShouldSerializeEndVoltage() => Kind == EaPointKind.Dem;
   public bool ShouldSerializeDeltaVoltage() => Kind == EaPointKind.Dem;

   public bool References(Guid pointId) => (UsesReference && ReferenceId == pointId) || (UsesPair && OtherPointId == pointId);

   /// <summary>复制编辑参数。普通编辑沿用身份，复制新增会传入新身份。</summary>
   public EaPointCondition Copy(Guid pointId) => new()
   {
      PointId = pointId, Name = Name, Kind = Kind, Enabled = Enabled, Voltage = Voltage, Target = Target,
      Crossing = Crossing, ReferenceId = ReferenceId, OtherPointId = OtherPointId,
      StartVoltage = StartVoltage, EndVoltage = EndVoltage, DeltaVoltage = DeltaVoltage
   };
}
