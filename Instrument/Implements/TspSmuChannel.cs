using System.Globalization;
using System.Text;
using Instrument.Extensions;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>2600 系列通道。只使用普通源/触发模型，不使用未确认的 pulser 扩展。</summary>
public sealed class TspSmuChannel : SmuChannel
{
    internal TspSmuChannel(SourceMeter instrument, string name, string protocolAddress)
        : base(instrument, name, protocolAddress) { }

    protected override void ValidateConfiguration(SmuConfiguration configuration)
    {
        // 2602B 的数字触发线为 1–14；未确认的电流、电压或脉宽极限不在这里猜测。
        if (configuration.Trigger.InputLine is > 14 || configuration.Trigger.OutputLines.Any(line => line > 14))
            throw new ArgumentException("Keithley 2602B 的触发线必须在 1–14 范围内。");
    }

    protected override void StartCore(SmuConfiguration configuration)
    {
        var c = configuration;
        var a = ProtocolAddress;
        var source = c.SourceMode == SourceMode.Current ? "i" : "v";
        var protection = c.SourceMode == SourceMode.Current ? "v" : "i";
        var limit = c.SourceMode == SourceMode.Current ? c.VoltageLimitVolts : c.CurrentLimitAmps;
        var triggered = c.OutputMode == SmuOutputMode.Pulse || c.Sweep is not null;
        var lines = new List<string>
        {
            $"{a}.abort()",
            $"{a}.source.output = {a}.OUTPUT_OFF",
            $"{a}.source.func = {a}.{(source == "i" ? "OUTPUT_DCAMPS" : "OUTPUT_DCVOLTS")}",
            $"{a}.source.limit{protection} = {F(limit)}",
            $"{a}.source.autorange{source} = {(c.SourceRange.HasValue ? 0 : 1)}",
            $"{a}.source.level{source} = {F(triggered ? 0 : c.Level)}",
            $"{a}.sense = {a}.{(c.SenseMode == SmuSenseMode.TwoWire ? "SENSE_LOCAL" : "SENSE_REMOTE")}",
            $"{a}.measure.nplc = {F(c.Nplc)}",
            $"{a}.measure.delay = {F(c.MeasurementDelay.TotalSeconds)}",
            $"{a}.measure.autorangei = {(c.CurrentRangeAmps.HasValue ? 0 : 1)}",
            $"{a}.measure.autorangev = {(c.VoltageRangeVolts.HasValue ? 0 : 1)}"
        };
        if (c.SourceRange is { } range) lines.Add($"{a}.source.range{source} = {F(range)}");
        if (c.CurrentRangeAmps is { } currentRange) lines.Add($"{a}.measure.rangei = {F(currentRange)}");
        if (c.VoltageRangeVolts is { } voltageRange) lines.Add($"{a}.measure.rangev = {F(voltageRange)}");
        if (!triggered)
        {
            lines.Add($"{a}.source.output = {a}.OUTPUT_ON");
            ExecuteTspScript(lines);
            return;
        }

        var points = c.Sweep?.PointCount ?? 0;
        var interval = c.OutputMode == SmuOutputMode.Pulse ? c.PulsePeriod : c.PointInterval;
        foreach (var buffer in new[] { "nvbuffer1", "nvbuffer2" })
        {
            lines.Add($"{a}.{buffer}.clear()");
            lines.Add($"{a}.{buffer}.appendmode = 1");
            lines.Add($"{a}.{buffer}.fillmode = {a}.{(c.Sweep is null ? "FILL_WINDOW" : "FILL_ONCE")}");
        }
        lines.AddRange(new[]
        {
            "trigger.timer[1].reset()",
            $"trigger.timer[1].delay = {F(interval.TotalSeconds)}",
            $"trigger.timer[1].count = {(points == 0 ? 0 : points - 1)}",
            "trigger.timer[1].passthrough = true",
            $"trigger.timer[1].stimulus = {a}.trigger.ARMED_EVENT_ID",
            "trigger.timer[2].reset()",
            $"trigger.timer[2].delay = {F(c.MeasurementDelay.TotalSeconds)}",
            "trigger.timer[2].count = 1",
            "trigger.timer[2].passthrough = false",
            "trigger.timer[2].stimulus = trigger.timer[1].EVENT_ID",
            $"{a}.trigger.arm.count = 1",
            $"{a}.trigger.arm.stimulus = 0",
            $"{a}.trigger.count = {points}",
            $"{a}.trigger.source.action = {a}.ENABLE",
            $"{a}.trigger.source.stimulus = trigger.timer[1].EVENT_ID",
            $"{a}.trigger.measure.action = {a}.ENABLE",
            $"{a}.trigger.measure.iv({a}.nvbuffer1, {a}.nvbuffer2)",
            $"{a}.trigger.measure.stimulus = trigger.timer[2].EVENT_ID",
            $"{a}.trigger.endsweep.action = {a}.SOURCE_IDLE"
        });
        if (c.Sweep is { } sweep)
            lines.Add($"{a}.trigger.source.linear{source}({F(sweep.Start)}, {F(sweep.Stop)}, {sweep.PointCount})");
        else lines.Add($"{a}.trigger.source.list{source}({{{F(c.Level)}}})");

        if (c.OutputMode == SmuOutputMode.Pulse)
        {
            lines.AddRange(new[]
            {
                "trigger.timer[3].reset()",
                $"trigger.timer[3].delay = {F(c.PulseWidth.TotalSeconds)}",
                "trigger.timer[3].count = 1",
                "trigger.timer[3].passthrough = false",
                "trigger.timer[3].stimulus = trigger.timer[1].EVENT_ID",
                $"{a}.trigger.endpulse.stimulus = trigger.timer[3].EVENT_ID",
                $"{a}.trigger.endpulse.action = {a}.SOURCE_IDLE"
            });
        }
        else
        {
            lines.Add($"{a}.trigger.endpulse.stimulus = {a}.trigger.MEASURE_COMPLETE_EVENT_ID");
            lines.Add($"{a}.trigger.endpulse.action = {a}.SOURCE_HOLD");
        }
        if (c.Trigger.InputLine is { } input)
        {
            lines.Add($"digio.trigger[{input}].mode = digio.TRIG_RISING");
            lines.Add($"{a}.trigger.arm.stimulus = digio.trigger[{input}].EVENT_ID");
        }
        foreach (var line in c.Trigger.OutputLines)
        {
            lines.Add($"digio.trigger[{line}].mode = digio.TRIG_FALLING");
            lines.Add($"digio.trigger[{line}].pulsewidth = {F(c.Trigger.OutputPulseWidth.TotalSeconds)}");
            lines.Add($"digio.trigger[{line}].stimulus = trigger.timer[1].EVENT_ID");
        }
        lines.Add($"{a}.source.output = {a}.OUTPUT_ON");
        lines.Add($"{a}.trigger.initiate()");
        if (c.Sweep is not null)
        {
            // 设备侧等待并关闭输出；Start 只上传脚本，ReadResult 使用独立结果预算等待它完成。
            lines.Add("waitcomplete()");
            lines.Add($"{a}.source.output = {a}.OUTPUT_OFF");
        }
        ExecuteTspScript(lines);
    }

    protected override SmuResult ReadCore(SmuConfiguration configuration)
    {
        var a = ProtocolAddress;
        if (configuration.Sweep is { } sweep)
        {
            var countText = QueryTspScript(new[] { $"print({a}.nvbuffer1.n, {a}.nvbuffer2.n)" }, 1)[0];
            var counts = Tokens(countText);
            if (counts.Length != 2 || counts.Any(t => t.ToDouble() != sweep.PointCount))
                throw new InstrumentCommandException($"扫描点数与配置不一致：{countText}");
            var lines = QueryTspScript(new[]
            {
                $"printbuffer(1, {sweep.PointCount}, {a}.nvbuffer1)",
                $"printbuffer(1, {sweep.PointCount}, {a}.nvbuffer2)"
            }, 2);
            var currents = Tokens(lines[0]);
            var voltages = Tokens(lines[1]);
            if (currents.Length != sweep.PointCount || voltages.Length != sweep.PointCount)
                throw new InstrumentCommandException("扫描电流和电压的数据长度不一致。");
            var readings = new SmuReading[sweep.PointCount];
            for (var index = 0; index < readings.Length; index++)
            {
                var setpoint = sweep.Start + (sweep.Stop - sweep.Start) * index / (sweep.PointCount - 1);
                readings[index] = new(setpoint, currents[index].ToDouble(), voltages[index].ToDouble(),
                    currents[index] + "\t" + voltages[index]);
            }
            if (Instrument.Query($"print({a}.source.output)").ToDouble() != 0)
                throw new InstrumentCommandException("扫描结果已返回，但设备未确认关闭输出。");
            return new(Name, Array.AsReadOnly(readings), true) { RawResponses = Array.AsReadOnly(lines) };
        }

        string response;
        if (configuration.OutputMode == SmuOutputMode.Pulse)
        {
            response = QueryTspScript(new[]
            {
                $"while {a}.nvbuffer1.n == 0 or {a}.nvbuffer2.n == 0 do delay(0.001) end",
                $"local n = math.min({a}.nvbuffer1.n, {a}.nvbuffer2.n)",
                $"print({a}.nvbuffer1.readings[n], {a}.nvbuffer2.readings[n])"
            }, 1)[0];
        }
        else response = Instrument.Query($"print({a}.measure.iv())");
        var pair = Tokens(response);
        if (pair.Length != 2) throw new InstrumentCommandException($"无法解析通道 I/V 响应：{response}");
        return new(Name, Array.AsReadOnly(new[]
        {
            new SmuReading(configuration.Level, pair[0].ToDouble(), pair[1].ToDouble(), response)
        }), false) { RawResponses = Array.AsReadOnly(new[] { response }) };
    }

    protected override void StopCore(SmuConfiguration configuration)
    {
        var lines = new List<string>
        {
            $"{ProtocolAddress}.abort()",
            $"{ProtocolAddress}.source.output = {ProtocolAddress}.OUTPUT_OFF"
        };
        if (configuration.OutputMode == SmuOutputMode.Pulse || configuration.Sweep is not null)
        {
            for (var timer = 1; timer <= 3; timer++) lines.Add($"trigger.timer[{timer}].reset()");
            foreach (var line in configuration.Trigger.OutputLines) lines.Add($"digio.trigger[{line}].stimulus = 0");
        }
        ExecuteTspScript(lines);
        // 写成功不等于执行成功：查询确认物理输出状态后才更新关闭标记。
        var state = Instrument.Query($"print({ProtocolAddress}.source.output)").ToDouble();
        if (state != 0) throw new InstrumentCommandException("设备未确认关闭通道输出。");
    }

    // 脚本只是本通道的协议格式，直接复用父仪器的事务，不再额外增加仪器继承层。
    private void ExecuteTspScript(IEnumerable<string> lines) => Instrument.Execute(BuildTspScript(lines));

    private string[] QueryTspScript(IEnumerable<string> lines, int responseLines)
        => Instrument.QueryLines(BuildTspScript(lines), responseLines);

    private static string BuildTspScript(IEnumerable<string> lines)
    {
        var builder = new StringBuilder("loadandrunscript barInstrument\n");
        foreach (var line in lines)
            if (!string.IsNullOrWhiteSpace(line)) builder.Append(line.TrimEnd('\r', '\n')).Append('\n');
        return builder.Append("endscript").ToString();
    }

    private static string[] Tokens(string value) =>
        value.Split(new[] { ',', '\t', ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
    private static string F(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
}
