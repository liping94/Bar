using System.Globalization;
using System.Text;
using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Extensions;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>2600 系列通道，使用 TSP 的源、测量和触发模型。</summary>
public class TspSmuChannel : SmuChannel, IDcSourceChannel, ISmuPointMeasurementChannel,
    IPulsedSourceChannel, ISmuSweepChannel
{
    internal TspSmuChannel(SourceMeter instrument, int physicalNumber, string name, string protocolAddress)
        : base(instrument, physicalNumber, name, protocolAddress) { }

    /// <inheritdoc />
    public void EnableOutput(double level, SmuSourceSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        settings.ValidateLevel(level);

        var lines = SourceSetup(settings, level);
        lines.Add($"{ProtocolAddress}.source.output = {ProtocolAddress}.OUTPUT_ON");
        StartOutput(() => ExecuteTspScript(lines), () => ShutDown(), exclusive: false,
            new CommandOptions { CancellationToken = cancellationToken });
    }

    /// <inheritdoc />
    public SmuReading Measure(SmuMeasurementSettings? settings = null, CommandOptions? options = null)
    {
        settings ??= new SmuMeasurementSettings();
        ValidateMeasurement(settings);
        return Instrument.ChannelTransaction(this, () =>
        {
            if (Instrument.IsExclusiveChannel(this))
                throw new InvalidOperationException("脉冲输出运行中，请读取脉冲采样缓冲区。");

            var lines = new List<string>();
            AddMeasurementSetup(lines, settings);
            lines.Add($"print({ProtocolAddress}.measure.iv())");
            return ParseReading(QueryTspScript(lines, 1)[0]);
        }, options);
    }

    /// <inheritdoc />
    public void EnablePulseOutput(SmuPulseSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ValidateSequence(settings.Source, settings.Measurement, settings.Period, settings.PulseWidth);
        settings.Source.ValidateLevel(settings.Level);
        var trigger = SnapshotTrigger(settings.Trigger);
        StartOutput(
            () => StartSequence(settings.Source, settings.Measurement, trigger, settings.Period,
                settings.PulseWidth, settings.Level, settings.Level, points: 0),
            () => ShutDown(trigger), exclusive: true,
            new CommandOptions { CancellationToken = cancellationToken });
    }

    /// <inheritdoc />
    public SmuReading ReadPulseSample(CommandOptions? options = null)
    {
        return Instrument.ChannelTransaction(this, () =>
        {
            if (!Instrument.IsExclusiveChannel(this))
                throw new InvalidOperationException("通道尚未启用脉冲输出。");

            var a = ProtocolAddress;
            // 等待外部触发时让每次查询都返回，避免等待样本的脚本占住仪器。
            var query = BuildTspScript([
                $"local n = math.min({a}.nvbuffer1.n, {a}.nvbuffer2.n)",
                "if n > 0 then",
                $"  print({a}.nvbuffer1.readings[n], {a}.nvbuffer2.readings[n])",
                "else print('waiting') end"
            ]);
            while (true)
            {
                Instrument.CheckOperationBudget();
                var response = Instrument.Query(query);
                if (response.Trim() != "waiting") return ParseReading(response);
                Thread.Sleep(1);
            }
        }, options);
    }

    /// <inheritdoc />
    public IReadOnlyList<SmuSweepPoint> RunSweep(SmuSweepSettings settings, CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ValidateSequence(settings.Source, settings.Measurement, settings.PointInterval, settings.PulseWidth);
        settings.Source.ValidateLevel(settings.Start);
        settings.Source.ValidateLevel(settings.End);
        if (settings.PointCount is < 2 or > 1_000_000)
            throw new ArgumentOutOfRangeException(nameof(settings), "扫描点数须为 2–1000000。");
        var trigger = SnapshotTrigger(settings.Trigger);
        return RunOutput(() =>
        {
            EnsureSweepBufferCapacity(settings.PointCount);
            StartSequence(settings.Source, settings.Measurement, trigger, settings.PointInterval,
                settings.PulseWidth, settings.Start, settings.End, settings.PointCount);
            CompleteSweep();
            return ReadSweep(settings.Start, settings.End, settings.PointCount);
        }, () => ShutDown(trigger), exclusive: true, keepOutput: false, options);
    }

    private List<string> SourceSetup(SmuSourceSettings settings, double level)
    {
        var a = ProtocolAddress;
        var source = settings.Mode == SourceMode.Current ? "i" : "v";
        var protection = settings.Mode == SourceMode.Current ? "v" : "i";
        var lines = new List<string>
        {
            $"{a}.abort()",
            $"{a}.source.output = {a}.OUTPUT_OFF",
        };
        AddConventionalModeSetup(lines);
        lines.AddRange([
            $"{a}.source.func = {a}.{(source == "i" ? "OUTPUT_DCAMPS" : "OUTPUT_DCVOLTS")}",
            $"{a}.source.limit{protection} = {F(settings.ComplianceLimit)}",
            $"{a}.source.autorange{source} = {(settings.SourceRange.HasValue ? 0 : 1)}"
        ]);
        if (settings.SourceRange is { } range) lines.Add($"{a}.source.range{source} = {F(range)}");
        lines.Add($"{a}.source.level{source} = {F(level)}");
        lines.Add($"{a}.sense = {a}.{(settings.SenseMode == SmuSenseMode.TwoWire ? "SENSE_LOCAL" : "SENSE_REMOTE")}");
        return lines;
    }

    /// <summary>在输出关闭后应用具体型号切换至常规源模式所需的指令。</summary>
    private protected virtual void AddConventionalModeSetup(List<string> lines) { }

    private void AddMeasurementSetup(List<string> lines, SmuMeasurementSettings settings)
    {
        var a = ProtocolAddress;
        lines.AddRange([
            $"{a}.measure.count = 1",
            $"{a}.measure.nplc = {F(settings.Nplc)}",
            $"{a}.measure.delay = {F(settings.Delay.TotalSeconds)}",
            $"{a}.measure.autorangei = {(settings.CurrentRangeAmps.HasValue ? 0 : 1)}",
            $"{a}.measure.autorangev = {(settings.VoltageRangeVolts.HasValue ? 0 : 1)}"
        ]);
        if (settings.CurrentRangeAmps is { } currentRange) lines.Add($"{a}.measure.rangei = {F(currentRange)}");
        if (settings.VoltageRangeVolts is { } voltageRange) lines.Add($"{a}.measure.rangev = {F(voltageRange)}");
    }

    private void StartSequence(SmuSourceSettings sourceSettings, SmuMeasurementSettings measurement,
        SmuTriggerSettings trigger, TimeSpan interval, TimeSpan? pulseWidth,
        double start, double end, int points)
    {
        var a = ProtocolAddress;
        var source = sourceSettings.Mode == SourceMode.Current ? "i" : "v";
        var protection = sourceSettings.Mode == SourceMode.Current ? "v" : "i";
        var lines = SourceSetup(sourceSettings, 0);
        AddMeasurementSetup(lines, measurement);
        foreach (var buffer in new[] { "nvbuffer1", "nvbuffer2" })
        {
            lines.Add($"{a}.{buffer}.clear()");
            lines.Add($"{a}.{buffer}.appendmode = 1");
            lines.Add($"{a}.{buffer}.fillmode = {a}.{(points == 0 ? "FILL_WINDOW" : "FILL_ONCE")}");
        }

        lines.AddRange([
            "trigger.timer[1].reset()",
            $"trigger.timer[1].delay = {F(interval.TotalSeconds)}",
            $"trigger.timer[1].count = {Math.Max(0, points - 1)}",
            "trigger.timer[1].passthrough = true",
            $"trigger.timer[1].stimulus = {a}.trigger.ARMED_EVENT_ID",
            $"{a}.trigger.arm.count = 1",
            $"{a}.trigger.arm.stimulus = 0",
            $"{a}.trigger.count = {points}",
            $"{a}.trigger.source.action = {a}.ENABLE",
            $"{a}.trigger.source.stimulus = trigger.timer[1].EVENT_ID",
            $"{a}.trigger.source.limit{protection} = {a}.LIMIT_AUTO",
            $"{a}.trigger.measure.action = {a}.ENABLE",
            $"{a}.trigger.measure.iv({a}.nvbuffer1, {a}.nvbuffer2)",
            // 源操作完成后进入测量，由 measure.delay 应用一次采样延时。
            $"{a}.trigger.measure.stimulus = 0",
            $"{a}.trigger.endsweep.action = {a}.SOURCE_IDLE"
        ]);
        lines.Add(points == 0
            ? $"{a}.trigger.source.list{source}({{{F(start)}}})"
            : $"{a}.trigger.source.linear{source}({F(start)}, {F(end)}, {points})");

        if (pulseWidth is { } width)
        {
            lines.AddRange([
                "trigger.timer[2].reset()",
                $"trigger.timer[2].delay = {F(width.TotalSeconds)}",
                "trigger.timer[2].count = 1",
                "trigger.timer[2].passthrough = false",
                "trigger.timer[2].stimulus = trigger.timer[1].EVENT_ID",
                $"{a}.trigger.endpulse.stimulus = trigger.timer[2].EVENT_ID",
                $"{a}.trigger.endpulse.action = {a}.SOURCE_IDLE"
            ]);
        }
        else
        {
            lines.Add($"{a}.trigger.endpulse.stimulus = {a}.trigger.MEASURE_COMPLETE_EVENT_ID");
            lines.Add($"{a}.trigger.endpulse.action = {a}.SOURCE_HOLD");
        }

        AddDigitalTriggers(lines, trigger, "trigger.timer[1].EVENT_ID");
        lines.Add($"{a}.source.output = {a}.OUTPUT_ON");
        lines.Add($"{a}.trigger.initiate()");
        ExecuteTspScript(lines);
    }

    /// <summary>等待硬件扫描退出，再关断输出。轮询期间仪器仍可接收中止命令。</summary>
    private protected void CompleteSweep()
    {
        var mask = ProtocolAddress == "smua" ? 2 : 4;
        while (true)
        {
            Instrument.CheckOperationBudget();
            if (((int)Instrument.Query("print(status.operation.sweeping.condition)").ToDouble() & mask) == 0) break;
            Thread.Sleep(1);
        }
        Instrument.Execute($"{ProtocolAddress}.source.output = {ProtocolAddress}.OUTPUT_OFF");
    }

    /// <summary>将可选外部输入接入 arm，向输出端发送低有效的逐点数字脉冲。</summary>
    private protected void AddDigitalTriggers(List<string> lines, SmuTriggerSettings trigger, string pointEvent)
    {
        if (trigger.InputLine is { } input)
        {
            lines.Add($"digio.trigger[{input}].mode = digio.TRIG_RISINGA");
            lines.Add($"digio.trigger[{input}].clear()");
            lines.Add($"{ProtocolAddress}.trigger.arm.stimulus = digio.trigger[{input}].EVENT_ID");
        }
        foreach (var line in trigger.OutputLines)
        {
            lines.Add($"digio.trigger[{line}].mode = digio.TRIG_FALLING");
            lines.Add($"digio.trigger[{line}].pulsewidth = {F(trigger.OutputPulseWidth.TotalSeconds)}");
            lines.Add($"digio.trigger[{line}].stimulus = {pointEvent}");
        }
    }

    /// <summary>检查两个缓冲区的点数，再将有符号的电流和电压按序组成测点。</summary>
    private protected IReadOnlyList<SmuSweepPoint> ReadSweep(double start, double end, int points)
    {
        var a = ProtocolAddress;
        var countText = Instrument.Query($"print({a}.nvbuffer1.n, {a}.nvbuffer2.n)");
        var counts = Tokens(countText);
        if (counts.Length != 2 || counts.Any(token => token.ToDouble() != points))
            throw new InstrumentCommandException($"扫描点数与配置不一致：{countText}");
        var lines = QueryTspScript([
            $"printbuffer(1, {points}, {a}.nvbuffer1)",
            $"printbuffer(1, {points}, {a}.nvbuffer2)"
        ], 2);
        var currents = Tokens(lines[0]);
        var voltages = Tokens(lines[1]);
        if (currents.Length != points || voltages.Length != points)
            throw new InstrumentCommandException("扫描电流和电压的数据长度不一致。");

        var readings = new SmuSweepPoint[points];
        for (var index = 0; index < readings.Length; index++)
        {
            var fraction = points == 1 ? 0 : (double)index / (points - 1);
            var setpoint = start * (1 - fraction) + end * fraction;
            var current = currents[index].ToDouble();
            var voltage = voltages[index].ToDouble();
            if (Math.Abs(current) >= 9.9e37 || Math.Abs(voltage) >= 9.9e37)
                throw new InstrumentCommandException($"源表第 {index + 1} 点的 I/V 超出测量范围。");
            readings[index] = new(setpoint, new SmuReading(current, voltage));
        }
        return Array.AsReadOnly(readings);
    }

    /// <summary>加电前确认 I/V 缓冲区容量。容量随型号以及时间戳、源设定值等缓冲项的配置变化。</summary>
    private protected void EnsureSweepBufferCapacity(int points)
    {
        var a = ProtocolAddress;
        var capacity = Instrument.Query($"print(math.min({a}.nvbuffer1.capacity, {a}.nvbuffer2.capacity))").ToDouble();
        if (capacity < points)
            throw new InstrumentCommandException($"源表 I/V 缓冲区容量为 {capacity:G} 点，无法完成 {points} 点扫描。");
    }

    /// <summary>中止触发、关闭物理输出并查询状态。专用模式在断电后退出。</summary>
    private protected void ShutDown(SmuTriggerSettings? trigger = null, bool restoreConventionalMode = false)
    {
        var a = ProtocolAddress;
        var lines = new List<string> { $"{a}.abort()", $"{a}.source.output = {a}.OUTPUT_OFF" };
        if (restoreConventionalMode) AddConventionalModeSetup(lines);
        if (trigger is not null)
        {
            lines.Add("trigger.timer[1].reset()");
            lines.Add("trigger.timer[2].reset()");
            foreach (var line in trigger.OutputLines) lines.Add($"digio.trigger[{line}].reset()");
            if (trigger.InputLine is { } input) lines.Add($"digio.trigger[{input}].reset()");
        }

        ExecuteTspScript(lines);
        // 写成功只说明命令已发送，输出状态以仪器读回为准。
        if (Instrument.Query($"print({a}.source.output)").ToDouble() != 0)
            throw new InstrumentCommandException("设备未确认关闭通道输出。");
    }

    private static void ValidateSequence(SmuSourceSettings source, SmuMeasurementSettings measurement,
        TimeSpan interval, TimeSpan? pulseWidth)
    {
        ArgumentNullException.ThrowIfNull(source);
        source.Validate();
        ValidateMeasurement(measurement);
        if (interval <= TimeSpan.Zero || measurement.Delay >= interval)
            throw new ArgumentException("点间隔必须为正数，采样延时须处于点间隔内。");
        if (pulseWidth is { } width && (width <= measurement.Delay || width > interval))
            throw new ArgumentException("脉宽必须大于采样延时，且不能超过脉冲周期。");
    }

    private static void ValidateMeasurement(SmuMeasurementSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        if (settings.Nplc is < 0.001 or > 25)
            throw new ArgumentOutOfRangeException(nameof(settings), "常规 2600B 源测模式的 NPLC 必须在 0.001–25 范围内。");
    }

    /// <summary>复制触发线，校验该系列的 DIO 线号、方向和脉宽。</summary>
    private protected static SmuTriggerSettings SnapshotTrigger(SmuTriggerSettings trigger)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(trigger.OutputLines);
        var outputs = trigger.OutputLines.ToArray();
        if (trigger.InputLine is < 1 or > 14 || outputs.Any(line => line is < 1 or > 14)
            || outputs.Distinct().Count() != outputs.Length
            || trigger.InputLine is { } input && outputs.Contains(input)
            || trigger.OutputPulseWidth <= TimeSpan.Zero)
            throw new ArgumentException("触发线必须在 1–14 范围内且不能重复或同时用作输入和输出，触发脉宽必须为正数。");
        return trigger with { OutputLines = outputs };
    }

    /// <summary>将多行命令作为一个 TSP 脚本提交给仪器。</summary>
    private protected void ExecuteTspScript(IEnumerable<string> lines) => Instrument.Execute(BuildTspScript(lines));

    private string[] QueryTspScript(IEnumerable<string> lines, int responseLines)
        => Instrument.QueryLines(BuildTspScript(lines), responseLines);

    private static string BuildTspScript(IEnumerable<string> lines)
    {
        var builder = new StringBuilder("loadandrunscript barInstrument\n");
        foreach (var line in lines) builder.Append(line).Append('\n');
        return builder.Append("endscript").ToString();
    }

    private static SmuReading ParseReading(string response)
    {
        var pair = Tokens(response);
        if (pair.Length != 2
            || !double.TryParse(pair[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var current)
            || !double.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var voltage)
            || !double.IsFinite(current) || !double.IsFinite(voltage)
            || Math.Abs(current) >= 9.9e37 || Math.Abs(voltage) >= 9.9e37)
            throw new InstrumentCommandException($"无法解析通道 I/V 响应：{response}");
        return new(current, voltage);
    }

    private static string[] Tokens(string value) =>
        value.Split([',', '\t', ' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    /// <summary>用不受系统区域设置影响的格式发送 TSP 数值。</summary>
    private protected static string F(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
}
