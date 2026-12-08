using BarChip.Hardware.Core.Interfaces;
using Instrument.Models;

namespace Instrument.Interfaces;

/// <summary>能够按外部硬件触发数字化采集的万用表。</summary>
public interface ITriggeredDigitizer : IDigitalMultimeter
{
    /// <summary>武装采集并确认进入等待后执行触发源回调，再校验和读回所有样本。</summary>
    /// <param name="settings">外部输入和每组数字化采样配置。</param>
    /// <param name="triggerCount">本次应收到的触发边沿数。</param>
    /// <param name="runTriggerSource">使用传入的剩余预算和取消令牌运行已租用的触发源，在输出收尾后返回。</param>
    /// <param name="options">本次操作的通信预算与取消令牌。</param>
    (TResult SourceResult, IReadOnlyList<DmmTriggeredSample> Samples) CaptureTriggered<TResult>(
        DmmTriggerSettings settings, int triggerCount, Func<CommandOptions, TResult> runTriggerSource,
        CommandOptions? options = null);
}
