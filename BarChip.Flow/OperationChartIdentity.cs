using System.Globalization;

namespace BarChip.Flow;

/// <summary>单个工位、Bar、Chip 内的曲线身份；配置 ID 不参与数据寻址。</summary>
public static class OperationChartIdentity
{
    public static string Create(string actionId, Guid nodeId, int scanNumber = 1, Guid? pointId = null)
        => $"{actionId}:{nodeId:N}:{scanNumber}" + (pointId.HasValue ? $":{pointId:N}" : "");

    public static int ScanCount(FlowNode node)
    {
        if (node.GetActionId() != "builtin.liv") return 1;
        var text = node.Parameters?.GetValueOrDefault("ActionTimes");
        if (string.IsNullOrWhiteSpace(text)) return 1;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) || count is < 1 or > 5)
            throw new ArgumentException($"节点“{node.Name}”的执行次数必须为 1–5。");
        return count;
    }
}
