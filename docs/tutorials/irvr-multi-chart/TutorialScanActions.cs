using BarChip.Flow.Operation;
using FlowEngine;

namespace BarChip.Flow.Actions;

// 复制到 BarChip.Flow/Actions/TutorialScanActions.cs。
// 两个动作只用于实操练习，不访问硬件，不提供真实测试判定。
[FlowAction(CurveTestPlan.IrvrActionId, "IRVR（教程模拟）",
    Display = "模拟数据，每次扫描生成一张独立图表", Icon = "Action")]
public sealed class IrvrScanAction : IFlowAction
{
    public string Name => "IRVR（教程模拟）";

    [FlowParameter("扫描次数", DefaultValue = 1, Minimum = 1, Maximum = 5,
        Required = true, Description = "每次扫描在首页显示一张独立图表")]
    public int? ActionTimes { get; set; } = 1;

    public async Task ExecuteAsync(IProcessContext context, CancellationToken token)
    {
        var data = context.GetData<OperationRunData>();
        var count = ActionTimes ?? throw new InvalidOperationException("请设置扫描次数。");
        if (count is < 1 or > 5) throw new InvalidOperationException("扫描次数必须为 1–5。");
        for (var scan = 1; scan <= count; scan++)
        {
            await context.WaitIfPausedAsync(token);
            token.ThrowIfCancellationRequested();
            await Task.Delay(100, token);
            // 实操用模拟数组；接真实设备时替换这两行，保留下方提交调用。
            var vr = Enumerable.Range(0, 51).Select(i => i / 10d).ToArray();
            var ir = vr.Select(v => (.02 + .01 * data.ChipNumber)
                * (Math.Exp(v / 2) - 1) * (1 + .15 * (scan - 1))).ToArray();
            data.RecordIrvr(vr, ir, scan);
            context.Log($"教程模拟 IRVR，第 {scan} 次，{vr.Length} 个点。");
        }
    }
}

[FlowAction(CurveTestPlan.TutorialLivActionId, "LIV（教程模拟）",
    Display = "不访问源表，用于验证 LIV 多图接入", Icon = "Liv")]
public sealed class TutorialLivScanAction : IFlowAction
{
    public string Name => "LIV（教程模拟）";

    [FlowParameter("扫描次数", DefaultValue = 1, Minimum = 1, Maximum = 5,
        Required = true, Description = "每次扫描在首页显示一张独立图表")]
    public int? ActionTimes { get; set; } = 1;

    public async Task ExecuteAsync(IProcessContext context, CancellationToken token)
    {
        var data = context.GetData<OperationRunData>();
        var count = ActionTimes ?? throw new InvalidOperationException("请设置扫描次数。");
        if (count is < 1 or > 5) throw new InvalidOperationException("扫描次数必须为 1–5。");
        for (var scan = 1; scan <= count; scan++)
        {
            await context.WaitIfPausedAsync(token);
            token.ThrowIfCancellationRequested();
            await Task.Delay(100, token);
            var current = Enumerable.Range(0, 51).Select(i => i * 2d).ToArray();
            var power = current.Select(i => Math.Max(0, i - 15) * (.8 + .05 * scan)).ToArray();
            var voltage = current.Select(i => 1 + i / 100 + .02 * data.ChipNumber).ToArray();
            data.RecordLiv(current, power, voltage, scan);
            context.Log($"教程模拟 LIV，第 {scan} 次，{current.Length} 个点。");
        }
    }
}
