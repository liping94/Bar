using BarChip.Common.Models;
using System.Text.RegularExpressions;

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

/// <summary>与同批其它列共用 X 的一列 Y 数据；SourceKey 匹配 Series 的数据键，坐标轴由配置决定。</summary>
public sealed record OperationCurveChannel(string SourceKey, double[] Y)
{
   public string? Name { get; init; }
}

/// <summary>测试中的曲线预览快照，不代表一颗 Chip 已完成，不参与结果统计。</summary>
public sealed record OperationCurveUpdate(int ChipNumber,
   IReadOnlyDictionary<string, IReadOnlyList<OperationCurveSeries>> Curves);

public sealed record OperationChipMeasurement(int ChipNumber, bool? Passed,
   IReadOnlyDictionary<string, IReadOnlyList<OperationCurveSeries>> Curves,
   double? Power, double? Voltage, double? Wavelength)
{
   public ResultItem Result { get; init; } = new();
   /// <summary>获取捕获测量记录时保存的属性分档明细。</summary>
   public IReadOnlyList<GradeMatchResult> Grades { get; init; } = [];
   /// <summary>获取捕获测量记录时保存的合格性判定；尚未记录判定时为 <see langword="null"/>。</summary>
   public QualificationEvaluationResult? Qualification { get; init; }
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
   /// <summary>获取当前 Chip 最近记录的合格性判定；开始新 Chip 后重置为 <see langword="null"/>。</summary>
   public QualificationEvaluationResult? Qualification { get; private set; }
   /// <summary>获取当前 Chip 最近记录的只读分档明细；开始新 Chip 后重置为空集合。</summary>
   public IReadOnlyList<GradeMatchResult> Grades { get; private set; } = Array.Empty<GradeMatchResult>();
   public string? CurrentActionId { get; private set; }
   public Guid CurrentNodeId { get; private set; }
   public int ScanNumber { get; private set; } = 1;
   public string CurrentChartKey => CurrentActionId is { } id
      ? OperationChartIdentity.Create(id, CurrentNodeId, ScanNumber, SpectralPoint?.PointId)
      : throw new InvalidOperationException("当前没有正在执行的 Action 节点。");

   public void BeginAction(string actionId, Guid nodeId, int scanNumber = 1)
   {
      if (string.IsNullOrWhiteSpace(actionId) || nodeId == Guid.Empty || scanNumber < 1)
         throw new ArgumentException("Action、节点和扫描序号必须有效。");
      CurrentActionId = actionId; CurrentNodeId = nodeId; ScanNumber = scanNumber;
   }
   public void EndAction() { CurrentActionId = null; CurrentNodeId = Guid.Empty; ScanNumber = 1; SpectralPoint = null; }
   public void RecordCurrentCurves(IReadOnlyList<OperationCurveSeries> series) => RecordCurves(CurrentChartKey, series);
   /// <summary>用共用 X 和多列 Y 替换当前图。每列需有唯一 SourceKey，Y 必须与 X 等长且数值有限。</summary>
   public void RecordCurrentCurves(double[] x, IReadOnlyList<OperationCurveChannel> channels)
      => RecordCurves(CurrentChartKey, CreateSharedXSeries(x, channels));
   public void AppendCurrentCurvePoint(string sourceKey, double x, double y, string? name = null)
      => AppendCurvePoint(CurrentChartKey, sourceKey, x, y, name);
   public void AppendCurrentCurvePoints(string sourceKey, double[] x, double[] y, string? name = null)
      => AppendCurvePoints(CurrentChartKey, sourceKey, x, y, name);
   /// <summary>整批追加共用 X 的多列 Y；校验失败不修改任意一列，成功后统一发布版本更新。</summary>
   public void AppendCurrentCurvePoints(double[] x, IReadOnlyList<OperationCurveChannel> channels)
      => AppendSharedXPoints(CurrentChartKey, x, channels);

   public void BeginChip(int chipNumber)
   {
      if (chipNumber < 1 || chipNumber > ChipCount) throw new ArgumentOutOfRangeException(nameof(chipNumber));
      lock (_curveSync)
      {
         ChipNumber = chipNumber;
         EndAction();
         SpectralPoint = null;
         Passed = null;
         Power = Voltage = Wavelength = null;
         Result = new();
         Qualification = null;
         Grades = Array.Empty<GradeMatchResult>();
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
      RecordCurves(CurrentChartKey,
         [new OperationCurveSeries(SpectralPoint.Name, wavelength, intensity) { SourceKey = "intensity" }]);
   }

   public void RecordLiv(double[] current, double[] power, double[] voltage)
   {
      var channels = new OperationCurveChannel[]
      {
         new("power", power) { Name = "Po (mW)" },
         new("voltage", voltage) { Name = "Vf (V)" }
      };
      RecordCurrentCurves(current, channels);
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

   /// <summary>Append several Y channels against one validated X batch as one atomic update.</summary>
   public void AppendCurvePoints(string chartKey, double[] x, IReadOnlyList<OperationCurveChannel> channels)
      => AppendSharedXPoints(chartKey, x, channels);

   private void AppendSharedXPoints(string chartKey, double[] x, IReadOnlyList<OperationCurveChannel> channels)
   {
      ValidateKeys(chartKey);
      ValidateSharedX(x, channels);
      var xCopy = (double[])x.Clone();
      var channelCopies = channels.Select(channel => channel with { Y = (double[])channel.Y.Clone() }).ToArray();
      ValidateSharedX(xCopy, channelCopies);
      lock (_curveSync)
      {
         EnsureChip();
         var existing = _curves.GetValueOrDefault(chartKey) ?? [];
         foreach (var channel in channelCopies)
         {
            var series = existing.FirstOrDefault(item => item.SourceKey == channel.SourceKey);
            if (series is not null && (series.RightAxis || channel.Name is not null && channel.Name != series.Name))
               throw new ArgumentException($"数据键 {channel.SourceKey} 已存在，但名称不同；请先清空或替换曲线。", nameof(channels));
         }
         foreach (var channel in channelCopies)
         {
            var buffer = GetOrAddSeries(chartKey, channel.SourceKey, channel.Name, false);
            buffer.X.AddRange(xCopy); buffer.Y.AddRange(channel.Y);
         }
         _curveVersion++;
      }
   }

   private static OperationCurveSeries[] CreateSharedXSeries(double[] x, IReadOnlyList<OperationCurveChannel> channels)
   {
      ValidateSharedX(x, channels);
      return channels.Select(channel => new OperationCurveSeries(
         channel.Name ?? channel.SourceKey, x, channel.Y) { SourceKey = channel.SourceKey }).ToArray();
   }

   private static void ValidateSharedX(double[] x, IReadOnlyList<OperationCurveChannel> channels)
   {
      ArgumentNullException.ThrowIfNull(x);
      ArgumentNullException.ThrowIfNull(channels);
      if (x.Length == 0 || x.Any(value => !double.IsFinite(value)))
         throw new ArgumentException("共用 X 必须是非空且全部为有限数值的数组。", nameof(x));
      if (channels.Count == 0) throw new ArgumentException("至少需要提交一个 Y 数据列。", nameof(channels));
      if (channels.Any(channel => channel is null)) throw new ArgumentException("数据列不能包含空项。", nameof(channels));
      var keys = channels.Select(channel => channel.SourceKey).ToArray();
      if (keys.Any(key => key is null || !Regex.IsMatch(key, @"^[A-Za-z][A-Za-z0-9_.-]{0,63}$")))
         throw new ArgumentException("每列必须提供有效的 SourceKey（字母开头，仅含字母、数字、点、下划线和连字符）。", nameof(channels));
      if (keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
         throw new ArgumentException("同一批数据的 SourceKey 不能重复。", nameof(channels));
      foreach (var channel in channels)
      {
         if (channel.Y is null || channel.Y.Length != x.Length)
            throw new ArgumentException($"数据键 {channel.SourceKey} 的 Y 长度必须与共用 X 长度相同。", nameof(channels));
         if (channel.Y.Any(value => !double.IsFinite(value)))
            throw new ArgumentException($"数据键 {channel.SourceKey} 的 Y 必须全部为有限数值。", nameof(channels));
      }
   }

   /// <summary>通用整图替换入口；所有 Series 校验通过后才替换，后续仍可追加。</summary>
   public void RecordCurves(string chartKey, IReadOnlyList<OperationCurveSeries> series)
   {
      ValidateKeys(chartKey);
      ArgumentNullException.ThrowIfNull(series);
      if (series.Count == 0) throw new ArgumentException("曲线集合不能为空。", nameof(series));
      if (series.Any(item => item is null)) throw new ArgumentException("曲线集合不能包含空项。", nameof(series));
      var keys = series.Where(s => !string.IsNullOrWhiteSpace(s.SourceKey)).Select(s => s.SourceKey!).ToArray();
      if (keys.Length != series.Count) throw new ArgumentException("每条曲线都必须提供 SourceKey。", nameof(series));
      if (keys.Any(key => !Regex.IsMatch(key, @"^[A-Za-z][A-Za-z0-9_.-]{0,63}$"))) throw new ArgumentException("曲线 SourceKey 格式无效。", nameof(series));
      if (keys.Distinct(StringComparer.Ordinal).Count() != keys.Length) throw new ArgumentException("同一张图的数据键不能重复。", nameof(series));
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
      if (sourceKey is not null && !Regex.IsMatch(sourceKey, @"^[A-Za-z][A-Za-z0-9_.-]{0,63}$"))
         throw new ArgumentException("数据键格式无效，需以字母开头，仅含字母、数字、点、下划线和连字符。", nameof(sourceKey));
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

   /// <summary>
   /// 将一次合格性结论合并到当前 Chip 的总体结论。
   /// </summary>
   /// <param name="passed">本次结论；<see langword="true"/> 表示合格，<see langword="false"/> 表示不合格。</param>
   /// <remarks>
   /// 当前结论已经为不合格时保持不变；否则使用本次结论。开始新 Chip 时由 BeginChip 重置结论。
   /// </remarks>
   public void SetVerdict(bool passed) => Passed = Passed == false ? false : passed;

   /// <summary>
   /// 替换当前 Chip 的合格性及分档明细，并合并合格性结论。
   /// </summary>
   /// <param name="qualification">当前测试结果对应的合格性判定及逐条规则明细。</param>
   /// <param name="grades">当前测试结果对应的属性分档明细。</param>
   /// <remarks>
   /// 必须先调用 <see cref="BeginChip"/>。本方法保存合格性结果引用，并复制分档集合为只读列表，
   /// 不对列表内对象执行深复制。未配置合格规则时保留现有结论；已有的不合格结论不会被合格结果覆盖。
   /// 分档状态不参与 Chip 结论合并。本方法只更新内存中的运行数据，不执行文件或数据库持久化。
   /// </remarks>
   /// <exception cref="ArgumentNullException">
   /// <paramref name="qualification"/> 或 <paramref name="grades"/> 为 <see langword="null"/>。
   /// </exception>
   /// <exception cref="InvalidOperationException">尚未调用 BeginChip 开始当前 Chip。</exception>
   public void RecordEvaluation(QualificationEvaluationResult qualification, IReadOnlyList<GradeMatchResult> grades)
   {
      ArgumentNullException.ThrowIfNull(qualification); ArgumentNullException.ThrowIfNull(grades);
      lock (_curveSync)
      {
         EnsureChip();
         Qualification = qualification;
         Grades = Array.AsReadOnly(grades.ToArray());
         if (qualification.Passed is { } passed) SetVerdict(passed);
      }
   }
   public bool HasCurve(string key) { lock (_curveSync) return _curves.ContainsKey(key); }
   /// <summary>
   /// 捕获当前 Chip 的测量数据、总体结论和已记录的判定明细。
   /// </summary>
   /// <returns>包含测试结果及曲线副本的测量记录，附带当前合格性和分档结果。</returns>
   /// <remarks>
   /// 本方法不重新执行判定。测试结果和曲线生成独立快照；合格性与分档明细沿用已记录的对象引用。
   /// </remarks>
   public OperationChipMeasurement Capture()
   {
      lock (_curveSync)
         return new(ChipNumber, Passed, SnapshotCurves(), Power, Voltage, Wavelength) { Result = Result.Snapshot(), Grades = Grades, Qualification = Qualification };
   }
}
