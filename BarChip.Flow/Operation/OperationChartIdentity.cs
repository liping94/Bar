using BarChip.Flow.Configuration;
using FlowEngine;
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

    /// <summary>图表和执行器共用的扫描轮数，至少为 1。</summary>
    public static int ScanCount(FlowNode node, FlowActionAttribute? metadata = null)
    {
        // 声明 SingleScanOnly 的节点只采集一次，由流程中的节点数量决定扫描次数。
        if (metadata?.SingleScanOnly == true) return 1;
        var text = node.Parameters?.GetValueOrDefault("ActionTimes");
        if (string.IsNullOrWhiteSpace(text)) return 1;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) || count is < 1 or > 5)
            throw new ArgumentException($"节点“{node.Name}”的执行次数必须为 1–5。");
        return count;
    }
}
