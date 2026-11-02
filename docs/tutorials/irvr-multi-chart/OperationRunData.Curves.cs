using BarChip.Flow.Configuration;
namespace BarChip.Flow.Operation;

// 复制到 BarChip.Flow/Operation/OperationRunData.Curves.cs。
// 原 OperationRunData 声明需要加 partial，并按教程调整 BeginChip 和三参数 RecordLiv。
public sealed partial class OperationRunData
{
    private CurveTestPlan? _curveNode;

    public void BeginCurveNode(FlowNode node)
    {
        if (ChipNumber < 1) throw new InvalidOperationException("请先开始当前 Chip。");
        if (_curveNode is not null) throw new InvalidOperationException("上一个曲线节点尚未结束。");
        _curveNode = CurveTestPlan.Create(node);
        // 同一节点再次进入时，不能用前一次结果冒充本次输出。
        for (var scan = 1; scan <= _curveNode.Count; scan++) _curves.Remove(_curveNode.Key(scan));
    }

    public void RequireCurveNodeResults()
    {
        var plan = _curveNode ?? throw new InvalidOperationException("当前没有曲线节点。");
        for (var scan = 1; scan <= plan.Count; scan++)
            if (!_curves.ContainsKey(plan.Key(scan)))
                throw new InvalidOperationException($"{plan.Name} 第 {scan} 次没有返回曲线数据。");
    }

    public void EndCurveNode() => _curveNode = null;

    public void RecordIrvr(double[] voltageVolts, double[] currentMicroamps, int scanNumber = 1)
        => RecordNodeCurves("IRVR", scanNumber, new[]
        {
            new OperationCurveSeries("反向电流 (μA)", voltageVolts, currentMicroamps)
                { SourceKey = "reverseCurrent" }
        });

    // 四参数重载：一次扫描一张图。原三参数重载转调此方法，默认第 1 次。
    public void RecordLiv(double[] currentMilliAmps, double[] powerMilliWatts,
        double[] voltageVolts, int scanNumber)
    {
        var series = new[]
        {
            new OperationCurveSeries("Po (mW)", currentMilliAmps, powerMilliWatts)
                { SourceKey = "power" },
            new OperationCurveSeries("Vf (V)", currentMilliAmps, voltageVolts, true)
                { SourceKey = "voltage" }
        };
        if (_curveNode is null)
        {
            // 保留脱离首页执行器的旧单图调用；生产多图路径必须先 BeginCurveNode。
            if (scanNumber != 1) throw new InvalidOperationException("多次扫描必须在曲线节点作用域内提交。");
            _curves["liv"] = SnapshotCurves(series);
            return;
        }
        RecordNodeCurves("LIV", scanNumber, series);
    }

    private void RecordNodeCurves(string usage, int scanNumber, OperationCurveSeries[] series)
    {
        var plan = _curveNode ?? throw new InvalidOperationException("请从首页测试运行，当前缺少曲线节点上下文。");
        if (plan.UsageKey != usage) throw new InvalidOperationException("当前节点与提交的曲线类型不一致。");
        var key = plan.Key(scanNumber);
        var snapshot = SnapshotCurves(series);
        _curves[key] = snapshot;
    }

    private static OperationCurveSeries[] SnapshotCurves(OperationCurveSeries[] series)
    {
        if (series.Length == 0) throw new ArgumentException("至少需要一条曲线。");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        return series.Select(item =>
        {
            if (item is null || item.X is null || item.Y is null
                || string.IsNullOrWhiteSpace(item.SourceKey) || !keys.Add(item.SourceKey))
                throw new ArgumentException("曲线数组不能为空，且数据键不能为空或重复。");
            return item.Snapshot();
        }).ToArray();
    }
}
