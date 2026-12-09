using System.Globalization;
using BarChip.Hardware.Core.Implements;
using BarChip.Hardware.Core.Interfaces;
using Instrument.Extensions;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>实现 Keithley 数字万用表共用的 SCPI 外部触发数字化流程。</summary>
public abstract class ScpiTriggeredDigitalMultimeter : ScpiDigitalMultimeter, ITriggeredDigitizer
{
    // 使用第二个默认缓冲区隔离前面板常规读数。每次采集清空该缓冲区。
    private const string CaptureBuffer = "\"defbuffer2\"";

    /// <summary>绑定一台使用独立通信会话的数字化仪或万用表模块。</summary>
    private protected ScpiTriggeredDigitalMultimeter(InstrumentOption options, string measurementSource)
        : base(options, measurementSource) { }

    /// <inheritdoc />
    public (TResult SourceResult, IReadOnlyList<DmmTriggeredSample> Samples) CaptureTriggered<TResult>(
        DmmTriggerSettings settings, int triggerCount, Func<CommandOptions, TResult> runTriggerSource,
        CommandOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(runTriggerSource);
        var sampleCount = ValidateCapture(settings, triggerCount);
        options ??= new CommandOptions();
        string input = settings.DigitalInputLine is { } line ? $"DIG{line}" : "EXT";
        // 采集及失败后的清理使用同一个会话锁，避免 ABOR 中止其他调用刚启动的模型。
        lock (SessionSync)
        {
            var attempted = false;
            try
            {
                return Transaction(() =>
                {
                    attempted = true;
                    Arm(settings, triggerCount, sampleCount, input);
                    WaitForState("WAITING");
                    var result = runTriggerSource(options with { Timeout = RemainingOperationTime() });
                    WaitForState("IDLE");
                    return (result, ReadCapture(sampleCount, input));
                }, options);
            }
            catch (Exception error) when (attempted)
            {
                // 原操作可能已取消。用自己的通信预算停止 DMM，保留触发源或采集异常。
                try { Execute(":ABOR"); }
                catch (Exception cleanup)
                {
                    Communication.Fault(cleanup);
                    error.Data["DigitizerAbortError"] = cleanup;
                }
                throw;
            }
        }
    }

    /// <summary>检查设备量程、采样组大小和 SCPI 延时边界。</summary>
    private int ValidateCapture(DmmTriggerSettings settings, int triggerCount)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Function is not (MeasurementFunction.Voltage or MeasurementFunction.Current)
            || !double.IsFinite(settings.Range) || settings.Range <= 0)
            throw new ArgumentException("数字化采集须设置电流或电压及对应的正量程。", nameof(settings));
        if (settings.Function == MeasurementFunction.Current)
            ValidateCurrentRange(settings.Range, nameof(settings));
        if (settings.DigitalInputLine is < 1 or > 6 || settings.SampleRate is < 1_000 or > 1_000_000
            || settings.Delay < TimeSpan.Zero || settings.Delay.Ticks == 1 || settings.Delay.TotalSeconds > 10_000)
            throw new ArgumentException("检查 DMM 触发输入（1–6）、采样率（1k–1M S/s）或采样延时。", nameof(settings));
        var total = (long)triggerCount * settings.SamplesPerTrigger;
        if (triggerCount < 1 || settings.SamplesPerTrigger < 1 || total > 1_000_000)
            throw new ArgumentOutOfRangeException(nameof(triggerCount), "一次采集的总样本数须为 1–1000000。");
        return (int)total;
    }

    /// <summary>设置数字化模式、缓冲区和逐边沿采样的触发模型。</summary>
    private void Arm(DmmTriggerSettings settings, int triggerCount, int sampleCount, string input)
    {
        var function = settings.Function == MeasurementFunction.Voltage ? "VOLT" : "CURR";
        Execute(":ABOR");
        Execute("*CLS");
        Execute(":FORM:DATA ASC");
        Execute($":SENS:DIG:FUNC \"{function}\"");
        Execute($":SENS:DIG:{function}:RANG {Format(settings.Range)}");
        Execute($":SENS:DIG:{function}:SRAT {settings.SampleRate}");
        Execute($":SENS:DIG:{function}:APER AUTO");
        if (settings.DigitalInputLine is { } line) Execute($":DIG:LINE{line}:MODE TRIG, IN");
        else ConfigureExternalTriggerInput();
        Execute($":TRIG:{input}:IN:EDGE FALL");
        Execute($":TRIG:{input}:IN:CLE");
        if (Query($":TRAC:POIN? {CaptureBuffer}").ToDouble() < sampleCount)
            Execute($":TRAC:POIN {sampleCount}, {CaptureBuffer}");
        Execute($":TRAC:CLE {CaptureBuffer}");
        Execute(":TRIG:LOAD \"Empty\"");
        Execute($":TRIG:BLOC:WAIT 1, {input}, NEV");
        var acquisitionBlock = 2;
        if (settings.Delay > TimeSpan.Zero)
            Execute($":TRIG:BLOC:DEL:CONS {acquisitionBlock++}, {Format(settings.Delay.TotalSeconds)}");
        Execute($":TRIG:BLOC:MDIG {acquisitionBlock}, {CaptureBuffer}, {settings.SamplesPerTrigger}");
        if (triggerCount > 1) Execute($":TRIG:BLOC:BRAN:COUN {acquisitionBlock + 1}, {triggerCount}, 1");

        var error = GetNextError();
        if (error.Code != 0) throw new InstrumentCommandException($"{GetType().Name} 触发配置失败：{error.RawResponse}");
        Execute(":INIT");
    }

    /// <summary>轮询触发模型状态，返回前确认已经开始等待或已正常完成。</summary>
    private void WaitForState(string expected)
    {
        while (true)
        {
            CheckOperation();
            var reply = Query(":TRIG:STAT?");
            var state = reply.Split([';', ','], 2)[0].Trim().ToUpperInvariant();
            if (state == expected) return;
            if (state is "FAILED" or "ABORTED" or "ABORTING" or "PAUSED" or "EMPTY")
                throw new InstrumentCommandException($"{GetType().Name} 触发模型未能到达 {expected}：{reply}");
            Thread.Sleep(10);
        }
    }

    /// <summary>校验触发有无漏读，并按缓冲顺序读回采样值和相对时间。</summary>
    private IReadOnlyList<DmmTriggeredSample> ReadCapture(int sampleCount, string input)
    {
        if (Query($":TRIG:{input}:IN:OVER?").ToDouble() != 0)
            throw new InstrumentCommandException($"{GetType().Name} 触发输入发生溢出，样本无法按点对齐。");
        if (Query($":TRAC:ACT? {CaptureBuffer}").ToDouble() != sampleCount)
            throw new InstrumentCommandException($"{GetType().Name} 未取得预期的 {sampleCount} 个样本。");

        var result = new DmmTriggeredSample[sampleCount];
        const int blockSize = 1000;
        for (var start = 0; start < sampleCount; start += blockSize)
        {
            var count = Math.Min(blockSize, sampleCount - start);
            var fields = Query($":TRAC:DATA? {start + 1}, {start + count}, {CaptureBuffer}, READ, REL").Split(',');
            if (fields.Length != count * 2)
                throw new InstrumentCommandException($"{GetType().Name} 采样值与相对时间的数量不匹配。");
            for (var index = 0; index < count; index++)
            {
                var value = fields[index * 2].ToDouble();
                // 仪器用 9.9e37 表示过量程，该值仍是有限浮点数。
                if (Math.Abs(value) >= 9.9e37)
                    throw new InstrumentCommandException($"{GetType().Name} 第 {start + index + 1} 个样本超出测量范围。");
                result[start + index] = new(value, fields[index * 2 + 1].ToDouble());
            }
        }
        return Array.AsReadOnly(result);
    }

    /// <summary>配置型号专有的外部触发端子方向。拥有独立输入端子的型号无需设置。</summary>
    private protected virtual void ConfigureExternalTriggerInput() { }

    /// <summary>以 SCPI 数值格式写入量程和延时。</summary>
    private static string Format(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
}
