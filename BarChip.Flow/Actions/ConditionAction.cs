using FlowEngine;

namespace BarChip.Flow.Actions;

/// <summary>可直接配置固定条件，也可切换为脚本计算运行时条件。</summary>
[FlowAction(Id, "条件判断", IsCondition = true, SupportsScript = true,
    Display = "按条件选择满足或不满足路线。脚本使用 Context.SelectOutput(FlowOutput.Success/ConditionNotMet)。", Icon = "Condition")]
public sealed class ConditionAction : IFlowAction
{
    public const string Id = "builtin.condition";
    public string Name => "条件判断";

    [FlowParameter("条件结果", DefaultValue = true)]
    public bool Value { get; set; } = true;

    public Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        context.SelectOutput(Value ? FlowOutput.Success : FlowOutput.ConditionNotMet);
        return Task.CompletedTask;
    }
}
