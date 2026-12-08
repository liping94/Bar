using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Extensions;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>2601B-PULSE 的 A 通道，额外提供独立于常规 TSP 脉冲的快沿电流扫描。</summary>
public sealed class TspFastPulseChannel : TspSmuChannel, ISmuFastPulseChannel
{
    internal TspFastPulseChannel(Keithley2601BPulse instrument) : base(instrument, 1, "a", "smua") { }

    /// <inheritdoc />
    public IReadOnlyList<SmuSweepPoint> RunFastPulseSweep(SmuFastPulseSettings settings, CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var trigger = SnapshotTrigger(settings.Trigger);
        ValidatePulse(settings, trigger);
        return RunOutput(() =>
        {
            EnsureSweepBufferCapacity(settings.PointCount);
            ConfigurePulser(settings, trigger);
            CheckPulserErrors("设置");
            ExecuteTspScript([
                "smua.source.output = smua.OUTPUT_ON",
                "smua.trigger.initiate()"
            ]);
            // 等最后一个完整脉冲结束，避免采样完成即提前关闭输出。
            CompleteSweep();
            if (Instrument.Query("print(smua.pulser.protect.tripped)").Trim() != "false")
                throw new InstrumentCommandException("2601B-PULSE 没有确认脉冲序列的保护状态正常。");
            CheckPulserErrors("扫描");
            return ReadSweep(settings.StartAmps, settings.EndAmps, settings.PointCount);
        }, () => ShutDown(trigger, restoreConventionalMode: true), exclusive: true, keepOutput: false, options);
    }

    /// <inheritdoc />
    private protected override void AddConventionalModeSetup(List<string> lines) =>
        lines.Add("smua.pulser.enable = smua.DISABLE");

    /// <summary>在输出关闭时初始化硬件脉宽、两个保护阈值、采样窗口与逐点触发。</summary>
    private void ConfigurePulser(SmuFastPulseSettings settings, SmuTriggerSettings trigger)
    {
        var lines = new List<string>
        {
            "smua.abort()",
            "smua.source.output = smua.OUTPUT_OFF",
            "errorqueue.clear()",
            "smua.pulser.enable = smua.DISABLE",
            "smua.source.func = smua.OUTPUT_DCAMPS",
            // Pulser 在脉冲间返回直流偏置，将偏置显式设为零。
            "smua.source.leveli = 0",
            "smua.measure.count = 1",
            "smua.measure.filter.enable = smua.FILTER_OFF",
            "smua.measure.rel.enablei = smua.REL_OFF",
            "smua.measure.rel.enablev = smua.REL_OFF",
            "smua.trigger.arm.count = 1",
            "smua.trigger.arm.stimulus = 0",
            $"smua.trigger.count = {settings.PointCount}",
            "smua.trigger.source.action = smua.ENABLE",
            "smua.trigger.measure.action = smua.ENABLE",
            "smua.trigger.measure.stimulus = 0",
            "smua.trigger.measure.iv(smua.nvbuffer1, smua.nvbuffer2)",
            $"smua.pulser.rangei = {F(settings.CurrentRangeAmps)}",
            $"smua.pulser.rangev = {F(settings.VoltageRangeVolts)}",
            $"smua.pulser.protect.sensev = {F(settings.SenseVoltageLimitVolts)}",
            $"smua.pulser.protect.sourcev = {F(settings.ForceVoltageLimitVolts)}",
            $"smua.pulser.measure.delay = {F(settings.MeasurementDelay.TotalSeconds)}",
            $"smua.pulser.measure.aperture = {F(settings.MeasurementAperture.TotalSeconds)}",
            $"smua.trigger.source.pulsewidth = {F(settings.PulseWidth.TotalSeconds)}"
        };
        foreach (var buffer in new[] { "smua.nvbuffer1", "smua.nvbuffer2" })
        {
            lines.Add($"{buffer}.clear()");
            lines.Add($"{buffer}.appendmode = 1");
            lines.Add($"{buffer}.fillmode = smua.FILL_ONCE");
        }

        // 单脉冲直接消费 ARMED 事件。多点由同一硬件定时器驱动 Pulser 和数字输出。
        var pointEvent = "smua.trigger.ARMED_EVENT_ID";
        if (settings.PointCount > 1)
        {
            lines.AddRange([
                "trigger.timer[1].reset()",
                $"trigger.timer[1].count = {settings.PointCount - 1}",
                $"trigger.timer[1].delay = {F(settings.Period.TotalSeconds)}",
                "trigger.timer[1].passthrough = true",
                $"trigger.timer[1].stimulus = {pointEvent}"
            ]);
            pointEvent = "trigger.timer[1].EVENT_ID";
        }
        lines.Add(settings.PointCount == 1
            ? $"smua.trigger.source.listi({{{F(settings.StartAmps)}}})"
            : $"smua.trigger.source.lineari({F(settings.StartAmps)}, {F(settings.EndAmps)}, {settings.PointCount})");
        lines.Add($"smua.trigger.source.stimulus = {pointEvent}");
        AddDigitalTriggers(lines, trigger, pointEvent);
        lines.Add("smua.pulser.enable = smua.ENABLE");
        ExecuteTspScript(lines);
    }

    /// <summary>在加电前拒绝不受支持的量程、保护范围以及放不进脉冲的采样窗口。</summary>
    private static void ValidatePulse(SmuFastPulseSettings settings, SmuTriggerSettings trigger)
    {
        if (settings.PointCount is < 1 or > 1_000_000 || settings.PointCount == 1 && settings.StartAmps != settings.EndAmps)
            throw new ArgumentException("脉冲数须为 1–1000000。单脉冲的起止设定值必须相同。", nameof(settings));
        if (settings.CurrentRangeAmps is not (1 or 5 or 10) || settings.VoltageRangeVolts is not (5 or 10))
            throw new ArgumentException("Pulser 电流量程为 1/5/10 A，电压量程为 5/10 V。", nameof(settings));
        if (!double.IsFinite(settings.StartAmps) || !double.IsFinite(settings.EndAmps)
            || Math.Max(Math.Abs(settings.StartAmps), Math.Abs(settings.EndAmps)) > settings.CurrentRangeAmps)
            throw new ArgumentException("脉冲设定电流须处于选定量程内。", nameof(settings));
        if (!double.IsFinite(settings.SenseVoltageLimitVolts) || !double.IsFinite(settings.ForceVoltageLimitVolts)
            || settings.SenseVoltageLimitVolts < 0.05 * settings.VoltageRangeVolts
            || settings.SenseVoltageLimitVolts > 2 * settings.VoltageRangeVolts
            || settings.ForceVoltageLimitVolts is < 2 or > 40)
            throw new ArgumentException("Sense 保护须为电压量程的 5%–200%，Force 保护须为 2–40 V。", nameof(settings));
        if (settings.PulseWidth.Ticks < 100 || settings.PulseWidth > TimeSpan.FromMilliseconds(65)
            || settings.Period <= settings.PulseWidth || settings.MeasurementDelay <= TimeSpan.Zero
            || settings.MeasurementAperture.Ticks < 10
            || settings.MeasurementDelay > settings.PulseWidth - settings.MeasurementAperture
            || trigger.OutputLines.Count != 0 && trigger.OutputPulseWidth >= settings.Period)
            throw new ArgumentException("检查 Pulser 脉宽、周期、数字触发宽度和脉内积分窗口。", nameof(settings));
    }

    /// <summary>读取仪器错误计数。配置错误时阻止输出，并返回第一条协议诊断。</summary>
    private void CheckPulserErrors(string step)
    {
        if (Instrument.Query("print(errorqueue.count)").ToDouble() == 0) return;
        throw new InstrumentCommandException($"2601B-PULSE {step}失败：{Instrument.Query("print(errorqueue.next())")}");
    }
}
