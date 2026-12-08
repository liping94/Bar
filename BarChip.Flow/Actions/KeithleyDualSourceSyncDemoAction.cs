using FlowEngine;
using Instrument.Models;

namespace BarChip.Flow.Actions;

/// <summary>
/// 在模拟时钟上演示两台 2601B 通过 TSP-Link 同步更新，主表再用数字 I/O 触发 DMM6500 采集。
/// </summary>
[FlowAction(ActionId, ActionName, Display = "模拟两台 2601B 逐点同步，DMM6500 每次触发采一组电压。",
    Icon = "Liv", Availability = FlowActionAvailability.Demonstration)]
public sealed class KeithleyDualSourceSyncDemoAction : BaseAction
{
    /// <summary>供流程保存和动作目录识别的稳定 ID。</summary>
    public const string ActionId = "example.keithley-dual-source-sync";
    private const string ActionName = "Keithley 双源同步采集（模拟）";

    // 示例接线由本 Action 定义。实机可从工位绑定查找设备，触发节点和线号由对应 Action 管理。
    private const string MasterKey = "smu1";
    private const string FollowerKey = "smu2";
    private const string DigitizerKey = "dmm1";
    private const int MasterNode = 1;
    private const int FollowerNode = 2;
    private const int TspLinkLine = 1;
    private const int DigitalOutputLine = 2;

    private const int SampleRate = 10_000;
    private const double FastSourceUpdateMs = 0.2;
    private const double SlowSourceUpdateMs = 0.35;
    private const int MaxPointCount = 100;
    private const int MaxTimingMs = 1000;
    private const int MaxSamplesPerTrigger = 64;

    /// <summary>两台源表共同更新的测点数量。</summary>
    [FlowParameter("测点数", DefaultValue = 5, Minimum = 1, Maximum = MaxPointCount, Order = 1)]
    public int PointCount { get; set; } = 5;

    /// <summary>相邻两次 TSP-Link 逐点触发的模拟间隔。</summary>
    [FlowParameter("点周期 (ms)", DefaultValue = 10, Minimum = 1, Maximum = MaxTimingMs, Order = 2)]
    public int PointPeriodMs { get; set; } = 10;

    /// <summary>两台源表都完成更新后，主表发送采集触发前的等待时间。</summary>
    [FlowParameter("源表稳定等待 (ms)", DefaultValue = 1, Minimum = 0, Maximum = MaxTimingMs, Order = 3)]
    public int SettlingDelayMs { get; set; } = 1;

    /// <summary>DMM6500 每次收到下降沿后采集的连续电压样本数。</summary>
    [FlowParameter("每次触发采样数", DefaultValue = 4, Minimum = 1, Maximum = MaxSamplesPerTrigger, Order = 4)]
    public int SamplesPerTrigger { get; set; } = 4;

    /// <inheritdoc />
    public override string Name => ActionName;

    /// <summary>演示准备、双源逐点更新、硬件触发、缓冲区读回和收尾的顺序。</summary>
    public override async Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken)
    {
        await context.WaitIfPausedAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        ValidateTiming();

        var points = new List<SimulatedPoint>(PointCount);
        var expectedSampleCount = PointCount * SamplesPerTrigger;
        var buffer = new List<DmmTriggeredSample>(expectedSampleCount);
        double firstTriggerMs = SlowSourceUpdateMs + SettlingDelayMs;

        try
        {
            context.Log($"[模拟] 2601B {MasterKey}（节点 {MasterNode}）与 {FollowerKey}（节点 {FollowerNode}）使用 TSP-Link 同步线 {TspLinkLine}。");
            context.Log($"[模拟] DMM6500 {DigitizerKey} 已进入等待，从 EXT TRIG IN 接收 {MasterKey} 数字输出线 {DigitalOutputLine} 的下降沿。");

            for (int index = 0; index < PointCount; index++)
            {
                await context.WaitIfPausedAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();

                // 同一条 TSP-Link 事件启动本点的两路源动作。交替模拟不同的先完成方。
                double stepMs = index * PointPeriodMs;
                bool masterFirst = index % 2 == 0;
                double masterReadyMs = stepMs + (masterFirst ? FastSourceUpdateMs : SlowSourceUpdateMs);
                double followerReadyMs = stepMs + (masterFirst ? SlowSourceUpdateMs : FastSourceUpdateMs);
                double triggerMs = Math.Max(masterReadyMs, followerReadyMs) + SettlingDelayMs;
                var point = new SimulatedPoint(5 + index, 2 + 0.5 * index, stepMs, masterReadyMs, followerReadyMs, triggerMs);
                points.Add(point);

                // 主表在两路都完成且稳定后才输出一次下降沿，DMM 将一组样本追加到同一个缓冲区。
                for (int sample = 0; sample < SamplesPerTrigger; sample++)
                {
                    double time = (triggerMs - firstTriggerMs) / 1000 + (double)sample / SampleRate;
                    // 两路设定值共同决定演示电压。叠加可复现的微小波动，便于核对每组数据。
                    double voltage = point.MasterCurrentMa * 0.01 + point.FollowerCurrentMa * 0.02
                        + 0.0005 * Math.Sin(buffer.Count + 1);
                    buffer.Add(new DmmTriggeredSample(voltage, time));
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (buffer.Count != expectedSampleCount)
                throw new InvalidOperationException("DMM6500 模拟缓冲区的样本数与触发点数不匹配。");

            // 与实机缓冲区读回相同，按照触发顺序和每组样本数匹配两路设定值。
            int pointNumber = 0;
            foreach (var (point, samples) in points.Zip(buffer.Chunk(SamplesPerTrigger)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                pointNumber++;
                var timing = $"TSP-Link {point.StepMs:F3} ms，{MasterKey} 就绪 {point.MasterReadyMs:F3} ms，"
                    + $"{FollowerKey} 就绪 {point.FollowerReadyMs:F3} ms，数字触发 {point.TriggerMs:F3} ms";
                var reading = $"DMM {samples.Length} 个样本，均值 {samples.Average(sample => sample.Value):F6} V"
                    + $"，缓冲区时间 {samples[0].RelativeSeconds * 1000:F3}–{samples[^1].RelativeSeconds * 1000:F3} ms";
                context.Log($"[模拟] 第 {pointNumber} 点，{point.MasterCurrentMa:F2}/{point.FollowerCurrentMa:F2} mA。{timing}。{reading}。");
            }
            context.Log($"[模拟] DMM6500 读回 {points.Count} 组、{buffer.Count} 个电压样本。");
        }
        finally
        {
            // 实机版在这里关断两路输出、中止采集并恢复使用过的触发线路。
            context.Log("[模拟] 收尾完成，两台源表关断输出，采集表退出触发。");
        }
    }

    /// <summary>确认本点的源动作、稳定等待和一组采样可在下一个触发点之前完成。</summary>
    private void ValidateTiming()
    {
        if (PointCount is < 1 or > MaxPointCount)
            throw new ArgumentOutOfRangeException(nameof(PointCount), $"测点数须在 1 至 {MaxPointCount} 之间。");
        if (PointPeriodMs is < 1 or > MaxTimingMs)
            throw new ArgumentOutOfRangeException(nameof(PointPeriodMs), $"点周期须在 1 至 {MaxTimingMs} ms 之间。");
        if (SettlingDelayMs is < 0 or > MaxTimingMs)
            throw new ArgumentOutOfRangeException(nameof(SettlingDelayMs), $"稳定等待须在 0 至 {MaxTimingMs} ms 之间。");
        if (SamplesPerTrigger is < 1 or > MaxSamplesPerTrigger)
            throw new ArgumentOutOfRangeException(nameof(SamplesPerTrigger), $"每次触发采样数须在 1 至 {MaxSamplesPerTrigger} 之间。");

        double samplingWindowMs = SamplesPerTrigger * 1000.0 / SampleRate;
        if (SlowSourceUpdateMs + SettlingDelayMs + samplingWindowMs >= PointPeriodMs)
            throw new InvalidOperationException("点周期须大于源表更新、稳定等待和 DMM 采样窗口的总时间。");
    }

    /// <summary>单点的两路源设定值，以及共享时钟上的启动、就绪和采集时间。</summary>
    private readonly record struct SimulatedPoint(double MasterCurrentMa, double FollowerCurrentMa,
        double StepMs, double MasterReadyMs, double FollowerReadyMs, double TriggerMs);
}
