namespace BarChip.Common.Models;

public sealed class VfPoint : ResultPointBase
{
   [Grade("电压",Id = "voltage",Unit = "V")]
   [ExportName("Vf", Id = "voltage", DisplayName = "电压", Unit = "V")]
   public double? Voltage { get; set; }
}
