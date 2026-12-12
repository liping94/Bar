using System.Linq.Expressions;
using BarChip.Common.Models;
using BarChip.Common.Models.Conditions;
using System.Text.RegularExpressions;

namespace BarChip.Flow.Operation;

public enum ManualTestMode { WholeBar, SingleChip }

public sealed record ManualTestRequest(string BarNo, Guid BarId, ManualTestMode Mode, int ChipNumber,
   BarChip.Flow.Runtime.FlowExecutionFilter ExecutionFilter);

/// <summary>
/// 测试数据与公共曲线配置共用的稳定数据键；显示名称可以单独修改。
/// </summary>
public static class OperationCurveSources
{
   public const string ReverseCurrent = "reverseCurrent";
}

/// <summary>
/// 按数据键标识的曲线系列。
/// </summary>
/// <param name="Name">名称。</param>
/// <param name="X">横坐标。</param>
/// <param name="Y">纵坐标。</param>
/// <param name="RightAxis">是否使用右侧纵轴。</param>
public sealed record OperationCurveSeries(string Name, double[] X, double[] Y, bool RightAxis = false)
{
   /// <summary>
   /// 曲线数值通道的数据键，用于匹配 Series 配置。
   /// </summary>
   public string? SourceKey { get; init; }
   /// <summary>
   /// 创建当前数据的快照。
   /// </summary>
   /// <returns>当前对象的副本。</returns>
   public OperationCurveSeries Snapshot()
   {
      ArgumentNullException.ThrowIfNull(X);
      ArgumentNullException.ThrowIfNull(Y);
      if (X.Length != Y.Length || X.Length == 0 || X.Any(x => !double.IsFinite(x)) || Y.Any(y => !double.IsFinite(y)))
         throw new ArgumentException("曲线必须包含等长、非空且有效的坐标数据。");
      return this with { X = (double[])X.Clone(), Y = (double[])Y.Clone() };
   }
}

/// <summary>
/// 与同批其它列共用 X 的一列 Y 数据；SourceKey 匹配 Series 的数据键，坐标轴由配置决定。
/// </summary>
/// <param name="SourceKey">曲线数值通道的数据键，用于匹配 Series 配置。</param>
/// <param name="Y">纵坐标。</param>
public sealed record OperationCurveChannel(string SourceKey, double[] Y)
{
   /// <summary>
   /// 名称。
   /// </summary>
   public string? Name { get; init; }
}

/// <summary>
/// 测试中的曲线预览快照，不代表一颗 Chip 已完成，不参与结果统计。
/// </summary>
/// <param name="ChipNumber">芯片编号。</param>
/// <param name="Curves">按图表键组织的曲线数据。</param>
public sealed record OperationCurveUpdate(int ChipNumber,
   IReadOnlyDictionary<string, IReadOnlyList<OperationCurveSeries>> Curves)
{
   /// <summary>当前实际采集的图表身份；结束或尚未开始采集时为空。</summary>
   public string? ActiveChartKey { get; init; }
   /// <summary>本颗 Chip 已经过的图表及其状态，未出现的图表仍为待采集。</summary>
   public IReadOnlyDictionary<string, OperationChartProgress> ChartProgress { get; init; }
      = new Dictionary<string, OperationChartProgress>();
}

/// <summary>
/// 单颗芯片测量完成时的结果快照。
/// </summary>
/// <param name="Result">本次测量的独立结果。</param>
/// <param name="Curves">按图表键组织的曲线数据。</param>
public sealed record OperationChipMeasurement(ResultItem Result,
   IReadOnlyDictionary<string, IReadOnlyList<OperationCurveSeries>> Curves)
{
   /// <summary>保存各测量实例的结束状态，历史图无需从曲线是否为空推断是否执行过。</summary>
   public IReadOnlyDictionary<string, OperationChartProgress> ChartProgress { get; init; }
      = new Dictionary<string, OperationChartProgress>();
   public int ChipNumber => Result.ChipNumber;
   public bool? Passed => Result.Passed;
   /// <summary>
   /// 获取捕获测量记录时保存的属性分档明细。
   /// </summary>
   public IReadOnlyList<GradeMatchResult> Grades { get; init; } = [];
   /// <summary>
   /// 获取捕获测量记录时保存的合格性判定；尚未记录判定时为 <see langword="null" />。
   /// </summary>
   public QualificationEvaluationResult? Qualification => Result.Qualification;
}

/// <summary>
/// 生产流程的业务数据。Action 或脚本通过 Context.GetData&lt;OperationRunData&gt;() 上报测量值。
/// </summary>
/// <param name="stationPlan">工位的测试条件、流程、点位和判定计划。</param>
/// <param name="barId">Bar 的稳定标识。</param>
/// <param name="barName">Bar 名称。</param>
/// <param name="slotNumber">料盒槽位号。</param>
/// <param name="chipCount">芯片数量。</param>
public sealed class OperationRunData(OperationStationPlan stationPlan, Guid barId, string barName, int slotNumber,
   int chipCount, IReadOnlyList<int>? chipNumbers = null, bool evaluateAutomaticGrades = true)
{
   internal OperationStationPlan StationPlan { get; } = stationPlan ?? throw new ArgumentNullException(nameof(stationPlan));
   /// <summary>宿主创建的本次运行参数快照；未由生产宿主创建的数据可能没有此值。</summary>
   public OperationRuntimeSnapshot? Runtime { get; set; }
   public Guid TestRunId { get; init; } = Guid.NewGuid();
   public string StationName { get; init; } = stationPlan.Station.StationName;
   public string? StationPrefix { get; init; } = stationPlan.Station.StationPrefix;
   public string? Operator { get; init; }
   public string? Product { get; init; }
   public string? Batch { get; init; }
   public string? Wafer { get; init; }
   public string? ModelName { get; init; }
   public string? ModelCode { get; init; }
   public string? SoftwareVersion { get; init; }
   public DateTimeOffset? TestStartTime { get; init; }
   public DateTimeOffset? TestEndTime { get; set; }
   /// <summary>本次运行使用的离屏图表导出器，由宿主在启动前设置。</summary>
   public IOperationChartImageExporter? ChartImageExporter { get; set; }
   /// <summary>由宿主在启动前提供的本工位图表实例快照。</summary>
   public IReadOnlyList<OperationChartTarget> ChartImageTargets { get; set; } = [];
   private readonly List<DeferredBarActionRequest> _deferredBarActions = [];
   /// <summary>当前实际路线到达且需在整根 Bar 完成后统一执行的延迟动作。</summary>
   public IReadOnlyList<DeferredBarActionRequest> DeferredBarActions => _deferredBarActions;

   /// <summary>登记整根 Bar 完成后需要执行的延迟动作（同一 Action 只登记首个到达节点）。</summary>
   public void RegisterDeferredAction(Guid nodeId, string actionId)
   {
      if (nodeId == Guid.Empty || string.IsNullOrWhiteSpace(actionId)) return;
      if (_deferredBarActions.Any(item => string.Equals(item.ActionId, actionId, StringComparison.Ordinal))) return;
      _deferredBarActions.Add(new DeferredBarActionRequest(nodeId, actionId));
   }

   private readonly object _curveSync = new();
   private readonly Dictionary<string, List<CurveBuffer>> _curves = new();
   private readonly Dictionary<string, OperationChartProgress> _chartProgress = new();
   private string? _activeChartKey;
   private long _measurementOrder;
   private long _curveVersion;

   /// <summary>
   /// 初始化 CurveBuffer 实例。
   /// </summary>
   /// <param name="sourceKey">曲线数值通道的数据键，用于匹配 Series 配置。</param>
   /// <param name="name">名称。</param>
   /// <param name="rightAxis">是否使用右侧纵轴。</param>
   private sealed class CurveBuffer(string? sourceKey, string name, bool rightAxis)
   {
      /// <summary>
      /// 曲线数值通道的数据键，用于匹配 Series 配置。
      /// </summary>
      public string? SourceKey { get; } = sourceKey;
      /// <summary>
      /// 名称。
      /// </summary>
      public string Name { get; } = name;
      /// <summary>
      /// 是否使用右侧纵轴。
      /// </summary>
      public bool RightAxis { get; } = rightAxis;
      /// <summary>
      /// 横坐标。
      /// </summary>
      public List<double> X { get; } = [];
      /// <summary>
      /// 纵坐标。
      /// </summary>
      public List<double> Y { get; } = [];
      /// <summary>
      /// 创建当前数据的快照。
      /// </summary>
      /// <returns>当前对象的副本。</returns>
      public OperationCurveSeries Snapshot() => new(Name, [.. X], [.. Y], RightAxis) { SourceKey = SourceKey };
   }
   /// <summary>
   /// 工位的稳定标识。
   /// </summary>
   public Guid StationId => StationPlan.Station.StationId;
   /// <summary>工位配置中的零基索引；未提供时为 -1。</summary>
   public int StationIndex => StationPlan.Station.StationIndex;
   /// <summary>
   /// Bar 的稳定标识。
   /// </summary>
   public Guid BarId { get; } = barId;
   /// <summary>
   /// Bar 名称。
   /// </summary>
   public string BarName { get; } = barName;
   /// <summary>
   /// 料盒槽位号。
   /// </summary>
   public int SlotNumber { get; } = slotNumber;
   /// <summary>Bar 在上料盒中的行列号，从左上角按 1 起算；无实际料盒的试运行为空。</summary>
   public (int Row, int Column)? MagazinePosition { get; init; }
   /// <summary>
   /// 芯片数量。
   /// </summary>
   public int ChipCount { get; } = chipCount;
   /// <summary>本轮实际执行的 Chip 编号；手动单颗模式只包含目标编号。</summary>
   public IReadOnlyList<int> ChipNumbers { get; } = chipNumbers?.ToArray() ?? Enumerable.Range(1, chipCount).ToArray();
   /// <summary>是否在 Chip 完成后自动执行参数分档汇总。</summary>
   public bool EvaluateAutomaticGrades { get; } = evaluateAutomaticGrades;
   /// <summary>
   /// 本次运行的全部测量点计划。
   /// </summary>
   public PointPlan PointPlan => StationPlan.Points;
   /// <summary>本次任务的工位配置快照。动作只读条件，测量值写入 Result。</summary>
   public StationTestSettings Settings => StationPlan.Station.TestSettings;
   /// <summary>
   /// 芯片编号。
   /// </summary>
   public int ChipNumber { get; private set; }
   /// <summary>
   /// 当前动作正在测量的配置点。
   /// </summary>
   public MeasurementPoint? CurrentPoint { get; set; }
   /// <summary>
   /// 是否通过测试。
   /// </summary>
   public bool? Passed => Result.Passed;
   /// <summary>
   /// 操作结果。
   /// </summary>
   public ResultItem Result { get; private set; } = new();
   /// <summary>
   /// 获取当前 Chip 最近记录的合格性判定；开始新 Chip 后重置为 <see langword="null" />。
   /// </summary>
   public QualificationEvaluationResult? Qualification => Result.Qualification;
   /// <summary>
   /// 获取当前 Chip 最近记录的只读分档明细；开始新 Chip 后重置为空集合。
   /// </summary>
   public IReadOnlyList<GradeMatchResult> Grades { get; private set; } = [];
   /// <summary>
   /// 当前执行动作的目录标识。
   /// </summary>
   public string? CurrentActionId { get; private set; }
   /// <summary>
   /// 当前执行流程节点的稳定标识。
   /// </summary>
   public Guid CurrentNodeId { get; private set; }
   /// <summary>
   /// 当前节点内的扫描序号，从 1 开始。LIV 节点只执行一次，此值为 1。
   /// </summary>
   public int ScanNumber { get; private set; } = 1;
   /// <summary>
   /// 当前节点、扫描次数及测量点对应的运行图表键。
   /// </summary>
   public string CurrentChartKey => CurrentActionId is { } id
      ? OperationChartIdentity.Create(id, CurrentNodeId, ScanNumber, CurrentPoint?.PointId)
      : throw new InvalidOperationException("当前没有正在执行的 Action 节点。");

   /// <summary>
   /// 设置当前动作、节点和扫描次数；测量点由对应来源的逐点执行器设置。
   /// </summary>
   /// <param name="actionId">动作目录中的稳定标识。</param>
   /// <param name="nodeId">流程节点标识。</param>
   /// <param name="scanNumber">当前扫描次数，从 1 开始。</param>
   public void BeginAction(string actionId, Guid nodeId, int scanNumber = 1)
   {
      if (string.IsNullOrWhiteSpace(actionId) || nodeId == Guid.Empty || scanNumber < 1)
         throw new ArgumentException("Action、节点和扫描序号必须有效。");
      CurrentActionId = actionId; CurrentNodeId = nodeId; ScanNumber = scanNumber;
   }
   /// <summary>
   /// 清除当前动作执行上下文。
   /// </summary>
   public void EndAction() { CurrentActionId = null; CurrentNodeId = Guid.Empty; ScanNumber = 1; CurrentPoint = null; }

   /// <summary>
   /// 在执行器进入一次实际采集时记录身份。即使尚无曲线，界面也能准确跟随当前点。
   /// </summary>
   public void BeginMeasurement()
   {
      lock (_curveSync)
      {
         EnsureChip();
         _activeChartKey = CurrentChartKey;
         _chartProgress[_activeChartKey] = new(OperationChartState.Acquiring, ++_measurementOrder);
         _curveVersion++;
      }
   }

   /// <summary>结束当前图的采集；失败时保留已有样本，错误只关联本图。</summary>
   public void EndMeasurement(OperationChartState state, string? error = null)
   {
      lock (_curveSync)
      {
         if (_activeChartKey is not { } key) return;
         if (state == OperationChartState.Completed && !_curves.ContainsKey(key)) state = OperationChartState.Empty;
         _chartProgress[key] = new(state, _chartProgress[key].Order, error);
         _activeChartKey = null;
         _curveVersion++;
      }
   }
   /// <summary>
   /// 保存当前运行图表的完整曲线数据。
   /// </summary>
   /// <param name="series">曲线系列配置集合。</param>
   public void RecordCurrentCurves(IReadOnlyList<OperationCurveSeries> series) => RecordCurves(CurrentChartKey, series);
   /// <summary>
   /// 用共用 X 和多列 Y 替换当前图。每列需有唯一 SourceKey，Y 必须与 X 等长且数值有限。
   /// </summary>
   /// <param name="x">横坐标。</param>
   /// <param name="channels">共用横坐标的数值通道集合。</param>
   public void RecordCurrentCurves(double[] x, IReadOnlyList<OperationCurveChannel> channels)
      => RecordCurves(CurrentChartKey, CreateSharedXSeries(x, channels));

   /// <summary>把当前 Chip 已提交的曲线保存为图片，返回实际文件的绝对路径。</summary>
   /// <param name="path">输出路径。省略扩展名时按格式补齐。</param>
   /// <param name="width">图片宽度，单位为像素。</param>
   /// <param name="height">图片高度，单位为像素。</param>
   /// <param name="format">图片格式，支持 jpg、jpeg、png、bmp、webp、svg。</param>
   /// <param name="chartKey">运行图表键，省略时使用当前节点、扫描轮次和测量点。</param>
   public string SaveChartImage(string path, int width = 500, int height = 300, string format = "jpg",
      string? chartKey = null)
      => SaveChartImageCore(path, width, height, format, chartKey);

   /// <summary>按名称导出当前 Chip 的一张已采集图表。</summary>
   /// <param name="path">图片输出路径。</param>
   /// <param name="chartName">曲线类型名称、采集节点名称或生产图表的完整标题。</param>
   /// <param name="width">图片宽度，单位为像素。</param>
   /// <param name="height">图片高度，单位为像素。</param>
   /// <param name="format">图片格式，默认 jpg。</param>
   /// <param name="nodeName">筛选流程编辑器中采集节点的名称。</param>
   /// <param name="scanNumber">筛选扫描轮次，从 1 开始。</param>
   /// <param name="pointName">筛选工位配置的测量点名称。</param>
   public string SaveChartImage(string path, string chartName, int width = 500, int height = 300,
      string format = "jpg", string? nodeName = null, int? scanNumber = null, string? pointName = null)
   {
      if (string.IsNullOrWhiteSpace(chartName)) throw new ArgumentException("图表名称不能为空。", nameof(chartName));
      if (scanNumber is <= 0) throw new ArgumentOutOfRangeException(nameof(scanNumber), "扫描轮次从 1 开始。");

      // 先在工位图表配置中唯一定位，避免因另一张同名图尚未采集而选错图。
      var matches = ChartImageTargets.Where(target =>
         (MatchesName(target.ChartTypeName, chartName) || MatchesName(target.NodeName, chartName)
            || MatchesName(target.Title, chartName))
         && (nodeName is null || MatchesName(target.NodeName, nodeName))
         && (scanNumber is null || target.ScanNumber == scanNumber)
         && (pointName is null || MatchesName(target.PointName, pointName))).ToArray();
      if (matches.Length == 0)
         throw new InvalidOperationException($"本次工位运行中找不到符合指定名称、节点、轮次和点位的图表“{chartName}”。");
      if (matches.Length > 1)
      {
         var choices = string.Join("、", matches.Take(5).Select(target => target.PointName is null
            ? $"{target.NodeName}（第 {target.ScanNumber} 轮）"
            : $"{target.NodeName}（第 {target.ScanNumber} 轮，{target.PointName}）"));
         throw new InvalidOperationException($"图表“{chartName}”匹配到 {matches.Length} 张图（{choices}），请指定唯一的节点名称、扫描轮次或测量点名称。");
      }

      var selected = matches[0];
      return SaveChartImageCore(path, width, height, format, selected.Key, selected.Title);
   }

   private static bool MatchesName(string? actual, string expected)
      => string.Equals(actual?.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase);

   private string SaveChartImageCore(string path, int width, int height, string format, string? chartKey,
      string? chartTitle = null)
   {
      if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("图片路径不能为空。", nameof(path));
      if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width), "图片宽度必须大于零。");
      if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height), "图片高度必须大于零。");
      var imageFormat = NormalizeImageFormat(format);
      if (imageFormat is not ("jpg" or "png" or "bmp" or "webp" or "svg"))
         throw new ArgumentException("图片格式必须为 jpg、jpeg、png、bmp、webp 或 svg。", nameof(format));

      var fullPath = Path.GetFullPath(path);
      if (string.IsNullOrEmpty(Path.GetFileName(fullPath)))
         throw new ArgumentException("图片路径必须包含文件名。", nameof(path));
      var extension = Path.GetExtension(fullPath);
      if (extension.Length == 0) fullPath = Path.ChangeExtension(fullPath, imageFormat);
      else if (NormalizeImageFormat(extension) != imageFormat)
         throw new ArgumentException("图片扩展名必须与指定的格式一致。", nameof(path));

      var exporter = ChartImageExporter ?? throw new InvalidOperationException("当前运行未配置图表图片导出服务。");
      var key = chartKey ?? CurrentChartKey;
      ValidateKeys(key);
      OperationCurveSeries[] curves;
      lock (_curveSync)
      {
         EnsureChip();
         if (!_curves.TryGetValue(key, out var series))
            throw new InvalidOperationException($"当前 Chip 的图表“{chartTitle ?? key}”尚未提交曲线数据。");
         curves = [.. series.Select(s => s.Snapshot())];
      }

      // 只在锁内复制数据，绘图和文件写入不占用采集锁。
      exporter.Save(key, curves, fullPath, width, height, imageFormat);
      return fullPath;
   }

   private static string NormalizeImageFormat(string? format)
   {
      var normalized = format?.Trim().TrimStart('.').ToLowerInvariant() ?? "";
      return normalized == "jpeg" ? "jpg" : normalized;
   }

   /// <summary>
   /// 向当前运行图表的指定数据通道追加一个采样点。
   /// </summary>
   /// <param name="sourceKey">曲线数值通道的数据键，用于匹配 Series 配置。</param>
   /// <param name="x">横坐标。</param>
   /// <param name="y">纵坐标。</param>
   /// <param name="name">名称。</param>
   public void AppendCurrentCurvePoint(string sourceKey, double x, double y, string? name = null)
      => AppendCurvePoint(CurrentChartKey, sourceKey, x, y, name);
   /// <summary>
   /// 向当前运行图表的指定数据通道追加一批采样点。
   /// </summary>
   /// <param name="sourceKey">曲线数值通道的数据键，用于匹配 Series 配置。</param>
   /// <param name="x">横坐标。</param>
   /// <param name="y">纵坐标。</param>
   /// <param name="name">名称。</param>
   public void AppendCurrentCurvePoints(string sourceKey, double[] x, double[] y, string? name = null)
      => AppendCurvePoints(CurrentChartKey, sourceKey, x, y, name);
   /// <summary>
   /// 整批追加共用 X 的多列 Y；校验失败不修改任意一列，成功后统一发布版本更新。
   /// </summary>
   /// <param name="x">横坐标。</param>
   /// <param name="channels">共用横坐标的数值通道集合。</param>
   public void AppendCurrentCurvePoints(double[] x, IReadOnlyList<OperationCurveChannel> channels)
      => AppendSharedXPoints(CurrentChartKey, x, channels);

   /// <summary>
   /// 开始记录当前芯片的测试数据。
   /// </summary>
   /// <param name="chipNumber">芯片编号。</param>
   public void BeginChip(int chipNumber)
   {
      if (chipNumber < 1 || chipNumber > ChipCount) throw new ArgumentOutOfRangeException(nameof(chipNumber));
      lock (_curveSync)
      {
         ChipNumber = chipNumber;
         EndAction();
         Result = new()
         {
            TestRunId = TestRunId, StationId = StationId, StationName = StationName,
            BarId = BarId, BarNo = BarName, ChipNumber = chipNumber, ChipId = $"{BarId:N}/{chipNumber}",
            Operator = Operator, ProductNo = Product, LotNo = Batch, WaferNo = Wafer,
            TestTime = DateTimeOffset.Now
         };
         Grades = [];
         _curves.Clear();
         _chartProgress.Clear();
         _activeChartKey = null;
         _measurementOrder = 0;
         _curveVersion++;
      }
   }

   /// <summary>
   /// 按当前运行点写入完整结果 DTO。校验来源和身份，复制全部数据，重复测量替换同一配置点。
   /// 支持结果补偿的 DTO 应传入原始测量值。
   /// </summary>
   public void RecordPoint<T>(Expression<Func<ResultItem, List<T>>> collection, T measurement) where T : ResultPointBase
      => RecordPointCore(collection, measurement, null);

   /// <summary>将本次 LIV 测量绑定到指定 LIV 条件，沿用测点写入器校验并保存结果。</summary>
   public void RecordLivResult(LivCondition condition, LivScanResult measurement)
   {
      ArgumentNullException.ThrowIfNull(condition);
      var point = PointPlan.Points(LivScanResult.SourceId)
         .SingleOrDefault(point => point.PointId == condition.PointId)
         ?? throw new InvalidOperationException("指定的 LIV 条件不属于本次运行的测量计划。");
      RecordPoint(result => result.LivResults, point, measurement);
   }

   /// <summary>按 1 起算的 LIV 条件序号记录本次 LIV 测量结果。</summary>
   public void RecordLivResult(int livIndex, LivScanResult measurement)
      => RecordLivResult(Settings.GetLivCondition(livIndex), measurement);

   /// <summary>按指定运行点写入结果，适用于一次扫描计算多个点或多个计量类别；支持补偿的 DTO 应传入原始值。</summary>
   public void RecordPoint<T>(Expression<Func<ResultItem, List<T>>> collection, MeasurementPoint point,
      T measurement) where T : ResultPointBase
   {
      ArgumentNullException.ThrowIfNull(point);
      RecordPointCore(collection, measurement, point);
   }

   private void RecordPointCore<T>(Expression<Func<ResultItem, List<T>>> collection, T measurement,
      MeasurementPoint? point) where T : ResultPointBase
   {
      lock (_curveSync)
      {
         EnsureChip();
         point ??= CurrentPoint ?? throw new InvalidOperationException("当前动作没有测量点上下文。");
         PointResultWriter.Record(Result, PointPlan, collection, point, measurement);
      }
   }

   /// <summary>
   /// 保存当前芯片的光谱测量数据。
   /// </summary>
   /// <param name="wavelength">波长。</param>
   /// <param name="intensity">光谱强度数据。</param>
   public void RecordSpectrum(double[] wavelength, double[] intensity)
   {
      if (CurrentPoint is null) throw new InvalidOperationException("当前没有正在执行的光谱点。");
      RecordCurves(CurrentChartKey,
         [new OperationCurveSeries(CurrentPoint.Name, wavelength, intensity) { SourceKey = "intensity" }]);
   }

   /// <summary>
   /// 通用逐点入口。chartKey 匹配首页图表，sourceKey 匹配公共配置中的 Series 数据键。
   /// </summary>
   /// <param name="chartKey">图表键。</param>
   /// <param name="sourceKey">曲线数值通道的数据键，用于匹配 Series 配置。</param>
   /// <param name="x">横坐标。</param>
   /// <param name="y">纵坐标。</param>
   /// <param name="name">名称。</param>
   /// <param name="rightAxis">是否使用右侧纵轴。</param>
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

   /// <summary>
   /// 追加一批采样点，不覆盖已有点；数组必须等长、非空且数值有限。
   /// </summary>
   /// <param name="chartKey">图表键。</param>
   /// <param name="sourceKey">曲线数值通道的数据键，用于匹配 Series 配置。</param>
   /// <param name="x">横坐标。</param>
   /// <param name="y">纵坐标。</param>
   /// <param name="name">名称。</param>
   /// <param name="rightAxis">是否使用右侧纵轴。</param>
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

   /// <summary>
   /// 将共用横坐标的一批数值通道作为一次完整更新提交。
   /// </summary>
   /// <param name="chartKey">图表键。</param>
   /// <param name="x">横坐标。</param>
   /// <param name="channels">共用横坐标的数值通道集合。</param>
   public void AppendCurvePoints(string chartKey, double[] x, IReadOnlyList<OperationCurveChannel> channels)
      => AppendSharedXPoints(chartKey, x, channels);

   /// <summary>
   /// 将共用横坐标的多列数据追加到对应曲线通道。
   /// </summary>
   /// <param name="chartKey">图表键。</param>
   /// <param name="x">横坐标。</param>
   /// <param name="channels">共用横坐标的数值通道集合。</param>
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

   /// <summary>
   /// 将共用横坐标的多列数值转换为曲线系列。
   /// </summary>
   /// <param name="x">横坐标。</param>
   /// <param name="channels">共用横坐标的数值通道集合。</param>
   /// <returns>按数据键标识的曲线系列集合。</returns>
   private static OperationCurveSeries[] CreateSharedXSeries(double[] x, IReadOnlyList<OperationCurveChannel> channels)
   {
      ValidateSharedX(x, channels);
      return
      [
         .. channels.Select(channel => new OperationCurveSeries(
            channel.Name ?? channel.SourceKey, x, channel.Y) { SourceKey = channel.SourceKey })
      ];
   }

   /// <summary>
   /// 检查横坐标与各数值通道的长度及内容。
   /// </summary>
   /// <param name="x">横坐标。</param>
   /// <param name="channels">共用横坐标的数值通道集合。</param>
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

   /// <summary>
   /// 通用整图替换入口；所有 Series 校验通过后才替换，后续仍可追加。
   /// </summary>
   /// <param name="chartKey">图表键。</param>
   /// <param name="series">曲线系列配置集合。</param>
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

   /// <summary>
   /// 同一颗 Chip 内重新扫描同一张图时可先清空；BeginChip 会自动清空所有图。
   /// </summary>
   /// <param name="chartKey">图表键。</param>
   public void ClearCurve(string chartKey)
   {
      ValidateKeys(chartKey);
      lock (_curveSync)
      {
         EnsureChip();
         if (_curves.Remove(chartKey)) _curveVersion++;
      }
   }

   /// <summary>
   /// 获取指定数据通道，不存在时创建新的曲线系列。
   /// </summary>
   /// <param name="chartKey">图表键。</param>
   /// <param name="sourceKey">曲线数值通道的数据键，用于匹配 Series 配置。</param>
   /// <param name="name">名称。</param>
   /// <param name="rightAxis">是否使用右侧纵轴。</param>
   /// <returns>指定来源键对应的可追加曲线缓冲区。</returns>
   private CurveBuffer GetOrAddSeries(string chartKey, string sourceKey, string? name, bool rightAxis)
   {
      EnsureChip();
      if (!_curves.TryGetValue(chartKey, out var series)) _curves[chartKey] = series = [];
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

   /// <summary>
   /// 确保已建立当前芯片的测试上下文。
   /// </summary>
   private void EnsureChip()
   {
      if (ChipNumber < 1)
         throw new InvalidOperationException("请先开始当前 Chip。");
   }

   /// <summary>
   /// 检查曲线数据通道键是否有效且唯一。
   /// </summary>
   /// <param name="chartKey">图表键。</param>
   /// <param name="sourceKey">曲线数值通道的数据键，用于匹配 Series 配置。</param>
   private static void ValidateKeys(string chartKey, string? sourceKey = null)
   {
      if (string.IsNullOrWhiteSpace(chartKey))
         throw new ArgumentException("图表键不能为空。", nameof(chartKey));
      if (sourceKey is not null && string.IsNullOrWhiteSpace(sourceKey))
         throw new ArgumentException("数据键不能为空。", nameof(sourceKey));
      if (sourceKey is not null && !Regex.IsMatch(sourceKey, @"^[A-Za-z][A-Za-z0-9_.-]{0,63}$"))
         throw new ArgumentException("数据键格式无效，需以字母开头，仅含字母、数字、点、下划线和连字符。", nameof(sourceKey));
   }

   /// <summary>
   /// 显示层定时读取独立快照；版本未变化时不复制数组。每个读取方维护自己的 version（初值 -1）。
   /// </summary>
   /// <param name="version">数据或组件版本。</param>
   /// <returns>当前芯片曲线数据的更新快照；没有更新时为 null。</returns>
   public OperationCurveUpdate? CaptureCurveUpdate(ref long version)
   {
      lock (_curveSync)
      {
         if (ChipNumber < 1 || version == _curveVersion) return null;
         var update = new OperationCurveUpdate(ChipNumber, SnapshotCurves())
         {
            ActiveChartKey = _activeChartKey,
            ChartProgress = new Dictionary<string, OperationChartProgress>(_chartProgress)
         };
         version = _curveVersion;
         return update;
      }
   }

   /// <summary>
   /// 复制当前图表中的曲线数据。
   /// </summary>
   /// <returns>按运行图表键组织的曲线数据副本。</returns>
   private Dictionary<string, IReadOnlyList<OperationCurveSeries>> SnapshotCurves()
      => _curves.ToDictionary(p => p.Key, p => (IReadOnlyList<OperationCurveSeries>)
         [.. p.Value.Select(s => s.Snapshot())]);

   /// <summary>
   /// 将一次合格性结论合并到当前 Chip 的总体结论。
   /// </summary>
   /// <param name="passed">本次结论；<see langword="true" /> 表示合格，<see langword="false" /> 表示不合格。</param>
   public void SetVerdict(bool passed) => Result.Passed = Result.Passed != false && passed;

   /// <summary>按本工位的计划执行合格性和分档评价，供流程中的显式判定调用。</summary>
   public void EvaluateResult(CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      var (qualificationPlan, gradePlan) = StationPlan.Evaluation;
      var qualification = Result.EvaluateQualification(qualificationPlan);
      var grades = Result.EvaluateGrades(gradePlan);
      cancellationToken.ThrowIfCancellationRequested();
      RecordEvaluation(qualification, grades);
   }

   /// <summary>只计算分档结果，不修改业务流程写入的 OK/NG 结论。</summary>
   public void EvaluateGrades(CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      var grades = Result.EvaluateGrades(StationPlan.Evaluation.Grading);
      cancellationToken.ThrowIfCancellationRequested();
      lock (_curveSync)
      {
         EnsureChip();
         Grades = Array.AsReadOnly([.. grades]);
      }
   }

   /// <summary>
   /// 替换当前 Chip 的合格性及分档明细，并合并合格性结论。
   /// </summary>
   /// <param name="qualification">当前测试结果对应的合格性判定及逐条规则明细。</param>
   /// <param name="grades">当前测试结果对应的属性分档明细。</param>
   public void RecordEvaluation(QualificationEvaluationResult qualification, IReadOnlyList<GradeMatchResult> grades)
   {
      ArgumentNullException.ThrowIfNull(qualification); ArgumentNullException.ThrowIfNull(grades);
      lock (_curveSync)
      {
         EnsureChip();
         Result.Qualification = qualification;
         Grades = Array.AsReadOnly([.. grades]);
         if (qualification.Passed is { } passed) SetVerdict(passed);
      }
   }
   /// <summary>
   /// 判断指定运行图表是否已有曲线数据。
   /// </summary>
   /// <param name="key">用于查找或绑定的键。</param>
   /// <returns>指定运行图表是否已有曲线数据的判断结果。</returns>
   public bool HasCurve(string key) { lock (_curveSync) return _curves.ContainsKey(key); }
   /// <summary>
   /// 捕获当前 Chip 的测量数据、总体结论和已记录的判定明细。
   /// </summary>
   /// <returns>包含测试结果及曲线副本的测量记录，附带当前合格性和分档结果。</returns>
   public OperationChipMeasurement Capture()
   {
      lock (_curveSync)
      {
         Result.TestTime = DateTimeOffset.Now;
         // 使用结果字段保存本次分档摘要，结构化明细供生产良率统计聚合，逐项明细供运行界面显示。
         Result.GradeDetails = Grades.Select(grade => new ResultGradeEntry
         {
            RuleNumber = grade.RuleNumber,
            DisplayName = grade.DisplayName,
            Status = grade.Status,
            GradeNumber = grade.Grade?.Number,
            GradeName = grade.Grade?.Name,
            GradeColor = grade.Grade?.Color
         }).ToList();
         if (Result.Rank is null && Grades.Count > 0)
            Result.Rank = string.Join("；", Grades.Select(grade =>
               $"{grade.DisplayName}={grade.Grade?.Name ?? grade.Status.ToString()}"));
         return new(Result.Snapshot(), SnapshotCurves())
         {
            Grades = Grades,
            ChartProgress = new Dictionary<string, OperationChartProgress>(_chartProgress)
         };
      }
   }

   /// <summary>采集当前运行时字段字典，供自定义文件路径模板按 Key 解析。</summary>
   public Dictionary<string, object?> BuildPathValues(
      int? actionIndex = null,
      IReadOnlyDictionary<string, object?>? extras = null)
   {
      var values = new Dictionary<string, object?>(StringComparer.Ordinal)
      {
         ["common|BarId"] = BarName,
         ["common|BarName"] = BarName,
         ["common|Product"] = Product,
         ["common|Batch"] = Batch,
         ["common|Wafer"] = Wafer,
         ["common|Tester"] = Operator,
         ["common|TestStartTime"] = TestStartTime ?? Result.TestTime,
         ["common|TestEndTime"] = TestEndTime,
         ["common|ExportTime"] = DateTimeOffset.Now,
         ["common|ModelName"] = ModelName,
         ["common|ModelCode"] = ModelCode,
         ["common|SoftwareVersion"] = SoftwareVersion,
         ["station|Name"] = StationName,
         ["station|Prefix"] = StationPrefix,
         ["chip|ChipNumber"] = ChipNumber > 0 ? ChipNumber : null,
         ["chip|SlotNumber"] = SlotNumber,
         ["run|ScanNumber"] = ScanNumber
      };

      if (CurrentPoint is { } point)
      {
         values["point|Order"] = point.Position + 1;
         values["point|Name"] = point.Name;
         if (point.Configuration<PointConditionBase>() is ConditionBaseItem indexed)
            values["point|Index"] = indexed.Index;
      }

      if (actionIndex is { } idx)
         values["run|ActionIndex"] = idx;

      if (extras is not null)
      {
         foreach (var pair in extras)
            values[pair.Key] = pair.Value;
      }

      return values;
   }
}
