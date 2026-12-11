namespace BarChip.Common.Models;

using Conditions;

public sealed class VfPoint : ResultPointBase, ICompensatedMeteringResult
{
   public const string SourceId = "vf";

   [DataField("电压", "V", CsvHeader = "Vf")]
   public double? Voltage { get; set; }

   void ICompensatedMeteringResult.ApplyCompensation(LinearCompensation compensation)
      => Voltage = compensation.Apply(Voltage);
}
