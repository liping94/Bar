namespace BarChip.Flow;

/// <summary>单个光谱点的运行快照。Position 是配置集合的位置，不依赖可重复的显示名称。</summary>
public sealed record OperationSpectralPoint(int Position, int ConfigurationIndex, string Name,
   double Value, bool IsPower, bool IthEnabled)
{
   public string Key => $"spectrum:{Position}";
}

public sealed record OperationCurveSeries(string Name, double[] X, double[] Y, bool RightAxis = false)
{
   public OperationCurveSeries Snapshot()
   {
      if (X.Length != Y.Length || X.Length == 0 || X.Any(x => !double.IsFinite(x)) || Y.Any(y => !double.IsFinite(y)))
         throw new ArgumentException("曲线必须包含等长、非空且有效的坐标数据。");
      return this with { X = (double[])X.Clone(), Y = (double[])Y.Clone() };
   }
}

public sealed record OperationChipMeasurement(int ChipNumber, bool? Passed,
   IReadOnlyDictionary<string, IReadOnlyList<OperationCurveSeries>> Curves,
   double? Power, double? Voltage, double? Wavelength);

/// <summary>生产流程的业务数据。Action 或脚本通过 Context.GetData&lt;OperationRunData&gt;() 上报测量值。</summary>
public sealed class OperationRunData(Guid stationId, Guid barId, string barName, int slotNumber,
   int chipCount, IReadOnlyList<OperationSpectralPoint> spectralPoints)
{
   private readonly Dictionary<string, IReadOnlyList<OperationCurveSeries>> _curves = new();
   public Guid StationId { get; } = stationId;
   public Guid BarId { get; } = barId;
   public string BarName { get; } = barName;
   public int SlotNumber { get; } = slotNumber;
   public int ChipCount { get; } = chipCount;
   public IReadOnlyList<OperationSpectralPoint> SpectralPoints { get; } = spectralPoints;
   public int ChipNumber { get; private set; }
   public OperationSpectralPoint? SpectralPoint { get; set; }
   public bool? Passed { get; private set; }
   public double? Power { get; set; }
   public double? Voltage { get; set; }
   public double? Wavelength { get; set; }

   public void BeginChip(int chipNumber)
   {
      if (chipNumber < 1 || chipNumber > ChipCount) throw new ArgumentOutOfRangeException(nameof(chipNumber));
      ChipNumber = chipNumber;
      SpectralPoint = null;
      Passed = null;
      Power = Voltage = Wavelength = null;
      _curves.Clear();
   }

   public void RecordSpectrum(double[] wavelength, double[] intensity)
   {
      if (SpectralPoint is null) throw new InvalidOperationException("当前没有正在执行的光谱点。");
      _curves[SpectralPoint.Key] = new[] { new OperationCurveSeries(SpectralPoint.Name, wavelength, intensity).Snapshot() };
   }

   public void RecordLiv(double[] current, double[] power, double[] voltage)
   {
      _curves["liv"] = new[]
      {
         new OperationCurveSeries("Po (mW)", current, power).Snapshot(),
         new OperationCurveSeries("Vf (V)", current, voltage, true).Snapshot()
      };
   }

   public void SetVerdict(bool passed) => Passed = Passed == false ? false : passed;
   public bool HasCurve(string key) => _curves.ContainsKey(key);
   public OperationChipMeasurement Capture() => new(ChipNumber, Passed,
      _curves.ToDictionary(p => p.Key, p => (IReadOnlyList<OperationCurveSeries>)p.Value.Select(s => s.Snapshot()).ToArray()),
      Power, Voltage, Wavelength);
}
