using BarChip.Flow.Configuration;
using System.Globalization;

namespace BarChip.Flow.Operation;

/// <summary>
/// 单个工位、Bar、Chip 内的曲线身份；配置 ID 不参与数据寻址。
/// </summary>
public static class OperationChartIdentity
{
    /// <summary>
    /// 根据 Action、节点、扫描次数和光谱点生成运行图表键。
    /// </summary>
    /// <param name="actionId">动作目录中的稳定标识。</param>
    /// <param name="nodeId">流程节点标识。</param>
    /// <param name="scanNumber">当前扫描次数，从 1 开始。</param>
    /// <param name="pointId">测量点的稳定标识。</param>
    /// <returns>区分 Action、流程节点、扫描次数及光谱点的稳定图表键。</returns>
    public static string Create(string actionId, Guid nodeId, int scanNumber = 1, Guid? pointId = null)
        => $"{actionId}:{nodeId:N}:{scanNumber}" + (pointId.HasValue ? $":{pointId:N}" : "");

    /// <summary>
    /// 获取动作节点配置的扫描次数。
    /// </summary>
    /// <param name="node">流程节点。</param>
    /// <returns>节点需要执行的扫描次数，至少为 1。</returns>
    public static int ScanCount(FlowNode node)
    {
        // 统一使用节点的 ActionTimes 约定，光谱和自定义采集与 LIV 共用扫描身份。
        // 未声明/未配置次数的节点仍只执行一次，显示组不判断业务 Action 名称。
        var text = node.Parameters?.GetValueOrDefault("ActionTimes");
        if (string.IsNullOrWhiteSpace(text)) return 1;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) || count is < 1 or > 5)
            throw new ArgumentException($"节点“{node.Name}”的执行次数必须为 1–5。");
        return count;
    }
}
