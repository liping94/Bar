using System;
using System.Threading;
using System.Threading.Tasks;
using FlowEngine;

namespace FlowActionExamples;

// 将此文件复制到已注册的业务程序集即可展示；文档目录本身不注册为内置 Action。
[FlowAction("example.repeat-log", "重复写日志",
    Display = "按指定间隔写入日志，支持暂停和取消。选择脚本后跳过本类执行逻辑。",
    IconGeometry = "M2,1 H14 V17 H2 Z M5,5 H11 M5,9 H11 M5,13 H9",
    SupportsScript = true)]
public sealed class RepeatLogAction : IFlowAction
{
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name => "重复写日志";

    /// <summary>
    /// 消息。
    /// </summary>
    [FlowParameter("消息", Description = "每次写入的文本。", Required = true, DefaultValue = "示例消息", Order = 0)]
    public string Message { get; set; } = "示例消息";

    /// <summary>
    /// 次数。
    /// </summary>
    [FlowParameter("次数", Description = "1 至 10 次。", DefaultValue = 1, Minimum = 1, Maximum = 10, Order = 1)]
    public int Count { get; set; } = 1;

    /// <summary>
    /// 间隔 (ms)。
    /// </summary>
    [FlowParameter("间隔 (ms)", DefaultValue = 100, Minimum = 0, Maximum = 60000, Order = 2)]
    public int IntervalMs { get; set; } = 100;

    /// <summary>
    /// 启用。
    /// </summary>
    [FlowParameter("启用", DefaultValue = true, Order = 3)]
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// 级别。
    /// </summary>
    [FlowParameter("级别", DefaultValue = FlowLogLevel.Information, Order = 4)]
    public FlowLogLevel Level { get; set; } = FlowLogLevel.Information;

    /// <summary>
    /// 附加数值。
    /// </summary>
    [FlowParameter("附加数值", Description = "可不填；填写时以小数点表示小数。", Minimum = 0, Maximum = 100, Order = 5)]
    public double? Value { get; set; }

    /// <summary>
    /// 异步执行当前操作。
    /// </summary>
    /// <param name="context">执行上下文。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Enabled) return;
        for (var i = 0; i < Count; i++)
        {
            await context.WaitIfPausedAsync(cancellationToken);
            context.Log(Value is { } value ? $"{Message}：{value}" : Message, Level);
            if (i + 1 < Count) await Task.Delay(IntervalMs, cancellationToken);
        }
    }
}
