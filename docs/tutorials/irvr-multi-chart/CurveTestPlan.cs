using BarChip.Flow.Configuration;
using System.Globalization;

namespace BarChip.Flow.Operation;

// 复制到 BarChip.Flow/Operation/CurveTestPlan.cs。首页与执行器共用同一套图表键规则。
public sealed record CurveTestPlan(Guid NodeId, string UsageKey, string Name, int Count)
{
    public const string IrvrActionId = "builtin.irvr";
    public const string TutorialLivActionId = "tutorial.liv";

    public static string? UsageFor(string actionId) => actionId switch
    {
        "builtin.liv" or TutorialLivActionId => "LIV",
        IrvrActionId => "IRVR",
        _ => null
    };

    public string Key(int scanNumber)
    {
        if (scanNumber < 1 || scanNumber > Count)
            throw new ArgumentOutOfRangeException(nameof(scanNumber));
        return $"{UsageKey.ToLowerInvariant()}:{NodeId:N}:{scanNumber}";
    }

    public static bool TryCreate(FlowNode node, out CurveTestPlan plan)
    {
        plan = null!;
        if (node.Kind != FlowNodeKind.Action || node.Id == Guid.Empty
            || UsageFor(node.GetActionId()) is not { } usage) return false;
        var count = 1;
        if (node.Parameters.TryGetValue("ActionTimes", out var text)
            && (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out count)
                || count is < 1 or > 5)) return false;
        plan = new(node.Id, usage, string.IsNullOrWhiteSpace(node.Name) ? usage : node.Name, count);
        return true;
    }

    public static CurveTestPlan Create(FlowNode node) => TryCreate(node, out var plan)
        ? plan : throw new InvalidOperationException($"节点“{node.Name}”不支持曲线输出，或扫描次数不是 1–5。");
}
