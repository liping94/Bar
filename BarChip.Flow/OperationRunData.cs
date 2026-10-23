using BarChip.Common.Models;

namespace BarChip.Flow;

/// <summary>测试数据与公共曲线配置共用的稳定数据键；显示名称可以单独修改。</summary>
public static class OperationCurveSources
{
   public const string ReverseCurrent = "reverseCurrent";
}

/// <summary>单个光谱点的运行快照。Position 是配置集合的位置，不依赖可重复的显示名称。</summary>
public sealed record OperationSpectralPoint(int Position, int ConfigurationIndex, string Name,
   double Value, bool IsPower, bool IthEnabled)
{
   public string Key => $"spectrum:{Position}";
   /// <summary>与配置及 OsaPoint 结果相同的稳定身份；Key 保留现有图表寻址行为。</summary>
   public Guid PointId { get; init; }
}

public sealed record OperationCurveSeries(string Name, double[] X, double[] Y, bool RightAxis = false)
{
   public string? SourceKey { get; init; }
   public OperationCurveSeries Snapshot()
   {
      ArgumentNullException.ThrowIfNull(X);
      ArgumentNullException.ThrowIfNull(Y);
      if (X.Length != Y.Length || X.Length == 0 || X.Any(x => !double.IsFinite(x)) || Y.Any(y => !double.IsFinite(y)))
         throw new ArgumentException("曲线必须包含等长、非空且有效的坐标数据。");
      return this with { X = (double[])X.Clone(), Y = (double[])Y.Clone() };
   }
}

/// <summary>测试中的曲线预览快照，不代表一颗 Chip 已完成，不参与结果统计。</summary>
public sealed record OperationCurveUpdate(int ChipNumber,
   IReadOnlyDictionary<string, IReadOnlyList<OperationCurveSeries>> Curves);

public sealed record OperationChipMeasurement(int ChipNumber, bool? Passed,
   IReadOnlyDictionary<string, IReadOnlyList<OperationCurveSeries>> Curves,
   double? Power, double? Voltage, double? Wavelength)
{
   public ResultItem Result { get; init; } = new();
   public IReadOnlyList<GradeMatchResult> Grades { get; init; } = [];
}

/// <summary>生产流程的业务数据。Action 或脚本通过 Context.GetData&lt;OperationRunData&gt;() 上报测量值。</summary>
public sealed class OperationRunData(Guid stationId, Guid barId, string barName, int slotNumber,
   int chipCount, IReadOnlyList<OperationSpectralPoint> spectralPoints)
{
   private const string IrvrCurrentName = "反向电流 (μA)";
   private readonly object _curveSync = new();
   private readonly Dictionary<string, List<CurveBuffer>> _curves = new();
   private long _curveVersion;

   private sealed class CurveBuffer(string? sourceKey, string name, bool rightAxis)
   {
      public string? SourceKey { get; } = sourceKey;
      public string Name { get; } = name;
      public bool RightAxis { get; } = rightAxis;
      public List<double> X { get; } = new();
      public List<double> Y { get; } = new();
      public OperationCurveSeries Snapshot() => new(Name, X.ToArray(), Y.ToArray(), RightAxis) { SourceKey = SourceKey };
   }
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
   public ResultItem Result { get; private set; } = new();

   public void BeginChip(int chipNumber)
   {
      if (chipNumber < 1 || chipNumber > ChipCount) throw new ArgumentOutOfRangeException(nameof(chipNumber));
      lock (_curveSync)
      {
         ChipNumber = chipNumber;
         SpectralPoint = null;
         Passed = null;
         Power = Voltage = Wavelength = null;
         Result = new();
         _curves.Clear();
         _curveVersion++;
      }
   }

   /// <summary>上报当前配置点的已计算测量值，不从曲线猜测中心波长或单位。</summary>
   public void RecordSpectralResult(double? centerWavelength, double? peakPower)
   {
      if (ChipNumber < 1 || SpectralPoint is not { } point)
         throw new InvalidOperationException("请在当前 Chip 的光谱点测试中上报结果。");
      if (point.PointId == Guid.Empty || SpectralPoints.Count(p => p.PointId == point.PointId) != 1)
         throw new InvalidOperationException("当前光谱点的配置身份缺失、重复或不属于本次测试。");
      if (centerWavelength.HasValue && !double.IsFinite(centerWavelength.Value)
          || peakPower.HasValue && !double.IsFinite(peakPower.Value))
         throw new ArgumentException("光谱测量值必须是有限数值，缺测请使用 null。");
      var points = Result.OsaPoints?.ToList() ?? [];
      if (points.Count(p => p?.PointId == point.PointId) > 1)
         throw new InvalidOperationException("测试结果包含重复点位身份。");
      var value = new OsaPoint { PointId = point.PointId, CenterWavelength = centerWavelength, PeakPower = peakPower };
      var index = points.FindIndex(p => p?.PointId == point.PointId);
      if (index < 0) points.Add(value); else points[index] = value;
      Result.OsaPoints = [.. points];
   }

   public void RecordSpectrum(double[] wavelength, double[] intensity)
   {
      if (SpectralPoint is null) throw new InvalidOperationException("当前没有正在执行的光谱点。");
      RecordCurves(SpectralPoint.Key,
         [new OperationCurveSeries(SpectralPoint.Name, wavelength, intensity) { SourceKey = "intensity" }]);
   }

   public void RecordLiv(double[] current, double[] power, double[] voltage)
   {
      RecordCurves("liv",
      [
         new OperationCurveSeries("Po (mW)", current, power) { SourceKey = "power" },
         new OperationCurveSeries("Vf (V)", current, voltage, true) { SourceKey = "voltage" }
      ]);
   }

   /// <summary>一次性替换此图的 IRVR 数据；边采集边显示请使用 AppendIrvrPoint。</summary>
   public void RecordIrvr(string chartKey, double[] voltageVolts, double[] currentMicroamps)
      => RecordCurves(chartKey,
         [new OperationCurveSeries(IrvrCurrentName, voltageVolts, currentMicroamps) { SourceKey = OperationCurveSources.ReverseCurrent }]);

   /// <summary>追加一个 IRVR 点。X 单位 V，Y 单位 μA；当前 Chip 内持续累积。</summary>
   public void AppendIrvrPoint(string chartKey, double voltageVolts, double currentMicroamps)
      => AppendCurvePoint(chartKey, OperationCurveSources.ReverseCurrent, voltageVolts, currentMicroamps, IrvrCurrentName);

   /// <summary>通用逐点入口。chartKey 匹配首页图表，sourceKey 匹配公共配置中的 Series 数据键。</summary>
   public void AppendCurvePoint(string chartKey, string sourceKey, double x, double y,
      string? name = null, bool rightAxis = false)
   {
      ArgumentNullException.ThrowIfNull(sourceKey);
      ValidateKeys(chartKey, sourceKey);
      if (!double.IsFinite(x) || !double.IsFinite(y)) throw new ArgumentException("曲线坐标必须是有限数值。");
      lock (_curveSync)
      {
         var buffer = GetOrAddSeries(chartKey, sourceKey, name, rightAxis);
         buffer.X.Add(x); buffer.Y.Add(y);
         _curveVersion++;
      }
   }

   /// <summary>追加一批采样点，不覆盖已有点；数组必须等长、非空且数值有限。</summary>
   public void AppendCurvePoints(string chartKey, string sourceKey, double[] x, double[] y,
      string? name = null, bool rightAxis = false)
   {
      ArgumentNullException.ThrowIfNull(sourceKey);
      ValidateKeys(chartKey, sourceKey);
      var points = new OperationCurveSeries(name ?? sourceKey, x, y, rightAxis).Snapshot();
      lock (_curveSync)
      {
         var buffer = GetOrAddSeries(chartKey, sourceKey, name, rightAxis);
         buffer.X.AddRange(points.X); buffer.Y.AddRange(points.Y);
         _curveVersion++;
      }
   }

   /// <summary>通用整图替换入口；所有 Series 校验通过后才替换，后续仍可追加。</summary>
   public void RecordCurves(string chartKey, IReadOnlyList<OperationCurveSeries> series)
   {
      ValidateKeys(chartKey);
      ArgumentNullException.ThrowIfNull(series);
      if (series.Count == 0) throw new ArgumentException("曲线集合不能为空。", nameof(series));
      var keys = series.Where(s => s.SourceKey is not null).Select(s => s.SourceKey).ToArray();
      if (keys.Distinct().Count() != keys.Length) throw new ArgumentException("同一张图的数据键不能重复。", nameof(series));
      var buffers = series.Select(s =>
      {
         var snapshot = s.Snapshot();
         var buffer = new CurveBuffer(snapshot.SourceKey, snapshot.Name, snapshot.RightAxis);
         buffer.X.AddRange(snapshot.X); buffer.Y.AddRange(snapshot.Y);
         return buffer;
      }).ToList();
      lock (_curveSync)
      {
         EnsureChip();
         _curves[chartKey] = buffers;
         _curveVersion++;
      }
   }

   /// <summary>同一颗 Chip 内重新扫描同一张图时可先清空；BeginChip 会自动清空所有图。</summary>
   public void ClearCurve(string chartKey)
   {
      ValidateKeys(chartKey);
      lock (_curveSync)
      {
         EnsureChip();
         if (_curves.Remove(chartKey)) _curveVersion++;
      }
   }

   private CurveBuffer GetOrAddSeries(string chartKey, string sourceKey, string? name, bool rightAxis)
   {
      EnsureChip();
      if (!_curves.TryGetValue(chartKey, out var series)) _curves[chartKey] = series = new();
      var buffer = series.FirstOrDefault(s => s.SourceKey == sourceKey);
      if (buffer is null)
      {
         buffer = new(sourceKey, name ?? sourceKey, rightAxis);
         series.Add(buffer);
      }
      else if (name is not null && name != buffer.Name || rightAxis != buffer.RightAxis)
         throw new ArgumentException("同一数据键的默认名称和轴属性必须保持一致；重新定义请先清空或替换曲线。");
      return buffer;
   }

   private void EnsureChip()
   {
      if (ChipNumber < 1)
         throw new InvalidOperationException("请先开始当前 Chip。");
   }

   private static void ValidateKeys(string chartKey, string? sourceKey = null)
   {
      if (string.IsNullOrWhiteSpace(chartKey))
         throw new ArgumentException("图表键不能为空。", nameof(chartKey));
      if (sourceKey is not null && string.IsNullOrWhiteSpace(sourceKey))
         throw new ArgumentException("数据键不能为空。", nameof(sourceKey));
   }

   /// <summary>显示层定时读取独立快照；版本未变化时不复制数组。每个读取方维护自己的 version（初值 -1）。</summary>
   public OperationCurveUpdate? CaptureCurveUpdate(ref long version)
   {
      lock (_curveSync)
      {
         if (ChipNumber < 1 || version == _curveVersion) return null;
         var update = new OperationCurveUpdate(ChipNumber, SnapshotCurves());
         version = _curveVersion;
         return update;
      }
   }

   private Dictionary<string, IReadOnlyList<OperationCurveSeries>> SnapshotCurves()
      => _curves.ToDictionary(p => p.Key, p => (IReadOnlyList<OperationCurveSeries>)p.Value.Select(s => s.Snapshot()).ToArray());

   public void SetVerdict(bool passed) => Passed = Passed == false ? false : passed;
   public bool HasCurve(string key) { lock (_curveSync) return _curves.ContainsKey(key); }
   public OperationChipMeasurement Capture()
   {
      lock (_curveSync)
         return new(ChipNumber, Passed, SnapshotCurves(), Power, Voltage, Wavelength) { Result = Result.Snapshot() };
   }
}
