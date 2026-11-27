namespace BarChip.Common.Models;

using BarChip.Common.Models.Conditions;

public sealed class VfPoint : ResultPointBase, ICompensatedMeteringResult
{
   public const string SourceId = "vf";

   [Grade("电压",Id = "voltage",Unit = "V")]
   [CsvTemplateField("Vf", Id = "voltage", DisplayName = "电压", Unit = "V")]
   public double? Voltage { get; set; }

   void ICompensatedMeteringResult.ApplyCompensation(LinearCompensation compensation)
      => Voltage = compensation.Apply(Voltage);
}
