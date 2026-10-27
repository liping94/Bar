using System.Globalization;
using System.Text;
using Instrument.Extensions;
using Instrument.Interfaces;
using Instrument.Models;

namespace Instrument.Implements;

/// <summary>
/// 初始化 SmuChannel 实例。
/// </summary>
/// <param name="command">执行命令。</param>
/// <param name="name">名称。</param>
public class SmuChannel(ICommandExecutor command, string name) : IScpiSmuChannel
{
    /// <summary>
    /// 名称。
    /// </summary>
    public string Name { get; set; } = name ?? throw new ArgumentNullException(nameof(name));

    /// <summary>
    /// 读取指定来源的数据。
    /// </summary>
    /// <returns>读取到的设备响应文本。</returns>
    public virtual string Read() => command.Read();
    /// <summary>
    /// 发送查询并返回匹配的结果。
    /// </summary>
    /// <param name="command1">设备控制命令。</param>
    /// <returns>与查询命令对应的响应文本。</returns>
    public string Query(string command1) => command.Query(command1);

    /// <summary>
    /// 测量延迟。
    /// </summary>
    public double MeasurementDelay { get; set; }
}

/// <summary>
/// 支持 TSP 的 SMU 通道。
/// </summary>
public sealed class TspSmuChannel : SmuChannel, ITspSmuChannel
{
    private readonly ITspCommandExecutor _commands;
    private string _curBufferName = "MyBufferCur";
    private string _voltBufferName = "MyBufferVolt";

    /// <summary>
    /// TSP 脚本中的通道名称。
    /// </summary>
    public string TspName { get; }

    /// <summary>
    /// 创建 TSP SMU 通道。
    /// </summary>
    /// <param name="commands">仪表命令执行接口。</param>
    /// <param name="name">通道逻辑名称，例如 a 或 b。</param>
    internal TspSmuChannel(ITspCommandExecutor commands, string name) : base(commands, name)
    {
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        Name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("通道名称不能为空。", nameof(name))
            : name;
        TspName = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("通道名称不能为空。", nameof(name))
            : $"smu{name}";
    }

    /// <summary>
    /// 关闭源表通道的电压或电流输出。
    /// </summary>
    public void DisableOutput()
    {
        _commands.Execute($"{TspName}.source.output=0");
    }

    /// <summary>
    /// 启用源表通道的触发输出。
    /// </summary>
    /// <param name="scripts">C# 脚本服务。</param>
    /// <param name="pulseWidth">脉冲宽度。</param>
    /// <param name="io">输入输出端口号。</param>
    private void TriggerOut(List<string> scripts, double pulseWidth, int io = 1)
    {
        if (io <= 0)
            return;
        var width = pulseWidth / 1000000;
        scripts.AddRange([
            $"digio.writebit({io},1)",
            $"digio.trigger[{io}].mode = digio.TRIG_RISING",
            $"digio.trigger[{io}].pulsewidth = {Format(width, "F10")}",
            $"digio.trigger[{io}].stimulus = trigger.timer[1].EVENT_ID",
        ]);
    }

    /// <summary>
    /// 关闭源表通道的触发输出。
    /// </summary>
    /// <param name="triggerIndex">触发器编号。</param>
    /// <returns>关闭触发时设备返回的文本。</returns>
    private string TriggerOff(int triggerIndex = 0) => $"digio.trigger[{triggerIndex}].stimulus = 0";


    /// <summary>
    /// 执行源表通道的暗电流测试。
    /// </summary>
    /// <param name="autoRange">是否自动计算坐标轴范围。</param>
    /// <param name="srRange">源输出量程。</param>
    /// <param name="srLevel">源输出值。</param>
    /// <param name="srDelay">源输出延迟。</param>
    /// <param name="msAutoRange">是否自动选择测量量程。</param>
    /// <param name="msRange">测量量程。</param>
    /// <param name="msSenseMode">测量接线方式。</param>
    /// <param name="msCount">测量次数。</param>
    /// <param name="msDelay">测量延迟。</param>
    /// <param name="msNplc">以电源周期数表示的测量积分时间。</param>
    /// <param name="delay">等待或采样延迟。</param>
    /// <returns>通道读取到的暗电流测量值。</returns>
    public double DarkTest(bool autoRange, double srRange, double srLevel, double srDelay, bool msAutoRange,
        double msRange,
        int msSenseMode, int msCount, int msDelay, double msNplc, int delay)
    {
        try
        {
            var builder = new StringBuilder();
            builder.AppendLine($"{TspName}.source.func={TspName}.OUTPUT_DCVOLTS");
            builder.AppendLine($"{TspName}.source.limiti = 0.0001");
            if (autoRange)
                builder.AppendLine($"{TspName}.source.autorangev = 1");
            else
                builder.AppendLine($"{TspName}.source.rangev = {Format(srRange, "F9")}");
            builder.AppendLine($"{TspName}.source.levelv ={Format(srLevel, "F9")}");
            builder.AppendLine($"{TspName}.source.delay = {Format(srDelay)}");
            if (msAutoRange)
                builder.AppendLine($"{TspName}.measure.autorangei = 1");
            else
                builder.AppendLine($"{TspName}.measure.rangei = {Format(msRange, "F10")}");
            builder.AppendLine($"{TspName}.sense = {TspName}.{(msSenseMode == 0 ? "SENSE_LOCAL" : "SENSE_REMOTE")}");
            builder.AppendLine($"{TspName}.measure.count ={msCount}");
            builder.AppendLine($"{TspName}.measure.delay ={msDelay}");
            builder.AppendLine($"{TspName}.measure.nplc ={Format(msNplc)}");
            builder.AppendLine($"{TspName}.source.output =1");
            builder.AppendLine($"print({TspName}.measure.i())");
            _commands.ExecuteScript(builder.ToString().Split("\n", StringSplitOptions.RemoveEmptyEntries));
            Thread.Sleep(delay <= 0 ? 0 : delay);
            return Math.Abs(Read().ToDouble()) * 1000000;
        }
        catch (Exception e)
        {
            _commands.DescribeError(e);
        }
        finally
        {
            DisableOutput();
        }

        return 0d;
    }

    /// <summary>
    /// 结束源表通道的扫描。
    /// </summary>
    public void CloseScan()
    {
        var builder = new StringBuilder();
        builder.AppendLine($"{TspName}.abort()");
        builder.AppendLine($"{TspName}.source.output = 0");
        _commands.Execute(builder.ToString());
    }

    /// <summary>
    /// 读取脉冲测试的结果数据。
    /// </summary>
    /// <param name="voltage">电压。</param>
    /// <param name="cur">电流值。</param>
    /// <returns>仪器返回的脉冲测量原始数据文本。</returns>
    public string DirectTestDataPulse(ref double voltage, ref double cur)
    {
        try
        {
            List<string> scripts =
            [
                $"printbuffer(1,1,{_curBufferName}{Name})",
                $"printbuffer(1,1,{_voltBufferName}{Name})"
            ];
            _commands.ExecuteScript(scripts);
            cur = Math.Abs(Read().ToDouble()) * 1000000;
            voltage = Math.Abs(Read().ToDouble());
        }
        catch (Exception e)
        {
            var error = _commands.DescribeError(e);
            return error;
        }

        return string.Empty;
    }

    /// <summary>
    /// 读取连续测试的结果数据。
    /// </summary>
    /// <param name="voltage">电压。</param>
    /// <param name="cur">电流值。</param>
    /// <returns>仪器返回的连续测量原始数据文本。</returns>
    public string DirectTestDataContinue(ref double voltage, ref double cur)
    {
        try
        {
            List<string> scripts = [$"print({TspName}.measure.i())", $"print({TspName}.measure.v())"];
            _commands.ExecuteScript(scripts);
            cur = Read().ToDouble() * 1.0e6;
            voltage = Read().ToDouble();
        }
        catch (Exception e)
        {
            var error = _commands.DescribeError(e);
            return error;
        }

        return string.Empty;
    }

    /// <summary>
    /// 配置脉冲扫描参数。
    /// </summary>
    public void PulseScanConfig()
    {
        try
        {
            List<string> scripts =
            [
                //脉冲扫描函数
                "function sweep_current_level(starti,stopi,npulse,pulse_period, pulse_width,meas_aperture,meas_delay,rangev,rangei,bias_current,triggerIO,triggerIOIM,triggerIOEA,print_data,triggerPulsewidth)",
                // 将脉冲发生器和SMU重置为默认条件
                $"{TspName}.reset()",
                // 启用快速电流脉冲发生器
                $"{TspName}.pulser.enable = {TspName}.ENABLE",
                $"{TspName}.pulser.protect.sensev = 10",
                // 配置读取缓冲区
                $"{TspName}.nvbuffer1.clear()",
                $"{TspName}.nvbuffer1.collecttimestamps = 1",
                $"{TspName}.nvbuffer2.collecttimestamps = 1",
                $"{TspName}.pulser.rangei = rangei",
                $"{TspName}.pulser.rangev = rangev",
                $"{TspName}.source.leveli = bias_current",
                "trigger.timer[1].reset()",
                "trigger.timer[1].delay = pulse_period",
                "trigger.timer[1].count = npulse",
                "trigger.timer[1].passthrough = false",
                $"trigger.timer[1].stimulus = {TspName}.trigger.ARMED_EVENT_ID",
                $"{TspName}.pulser.measure.delay = meas_delay",
                $"{TspName}.pulser.measure.aperture = meas_aperture",
                $"{TspName}.trigger.count = npulse",
                $"{TspName}.trigger.source.lineari(starti, stopi, npulse)",
                $"{TspName}.trigger.source.action = {TspName}.ENABLE",
                $"{TspName}.trigger.source.pulsewidth = pulse_width",
                $"{TspName}.trigger.source.stimulus = trigger.timer[1].EVENT_ID",
                $"{TspName}.trigger.measure.action = {TspName}.ENABLE",
                $"{TspName}.trigger.measure.iv({TspName}.nvbuffer1, {TspName}.nvbuffer2)",
                "digio.writebit(triggerIO, 0)",
                "digio.trigger[triggerIO].mode = 2",
                "digio.trigger[triggerIO].pulsewidth = triggerPulsewidth",
                "digio.trigger[triggerIO].stimulus = trigger.timer[1].EVENT_ID",
                "digio.writebit(triggerIOIM, 0)",
                "digio.trigger[triggerIOIM].mode = 2",
                "digio.trigger[triggerIOIM].pulsewidth = triggerPulsewidth",
                "digio.trigger[triggerIOIM].stimulus = trigger.timer[1].EVENT_ID",
                "digio.writebit(triggerIOEA, 0)",
                "digio.trigger[triggerIOEA].mode = 2",
                "digio.trigger[triggerIOEA].pulsewidth = triggerPulsewidth",
                "digio.trigger[triggerIOEA].stimulus = trigger.timer[1].EVENT_ID",
                $"{TspName}.source.output = {TspName}.OUTPUT_ON",
                $"{TspName}.trigger.initiate()",
                "waitcomplete()",
                $"{TspName}.source.output = {TspName}.OUTPUT_OFF",
                $"{TspName}.pulser.enable = {TspName}.DISABLE",
                "if print_data == 0 then",
                $"printbuffer(1, {TspName}.nvbuffer1.n, {TspName}.nvbuffer1)",
                $"printbuffer(1, {TspName}.nvbuffer2.n, {TspName}.nvbuffer2)",
                "else",
                "end",
                "end"
            ];
            scripts = scripts.Select(p => $"{p}\r").ToList();
            _commands.ExecuteScript(scripts);
        }
        catch (Exception e)
        {
            var error = _commands.DescribeError(e);
            _commands.Publish(new OutputInfo(e.HResult, error));
            DisableOutput();
        }
    }

    /// <summary>
    /// 配置分段脉冲参数。
    /// </summary>
    /// <param name="port">通信端口。</param>
    public void PulseConfigDiv(int port)
    {
        try
        {
            List<string> scripts =
            [
                "function sweep_current_level(starti,stopi,npulse,pulse_period, pulse_width,meas_aperture,meas_delay,rangev,rangei,bias_current,triggerIO,print_data,triggerPulsewidth)",
                $"{TspName}.reset()",
                $"{TspName}.pulser.enable = {TspName}.ENABLE",
                $"{TspName}.nvbuffer1.clear()",
                $"{TspName}.nvbuffer2.clear()",
                $"{TspName}.nvbuffer1.collecttimestamps = 1",
                $"{TspName}.nvbuffer2.collecttimestamps = 1",
                $"{TspName}.pulser.rangei = rangei",
                $"{TspName}.pulser.rangev = rangev",
                $"{TspName}.source.leveli = bias_current",
                "trigger.timer[1].reset()",
                "trigger.timer[1].delay = pulse_period",
                "trigger.timer[1].count = npulse",
                "trigger.timer[1].passthrough = false",
                $"trigger.timer[1].stimulus ={port}",
                $"digio.readbit({port},1)",
                $"digio.trigger[{port}].mode = digio.TRIG_RISING",
                $"{TspName}.pulser.measure.delay = meas_delay",
                $"{TspName}.pulser.measure.aperture = meas_aperture",
                $"{TspName}.trigger.count = npulse",
                $"{TspName}.trigger.source.lineari(starti, stopi, npulse)",
                $"{TspName}.trigger.source.action = {TspName}.ENABLE",
                $"{TspName}.trigger.source.pulsewidth = pulse_width",
                $"{TspName}.trigger.source.stimulus = trigger.timer[1].EVENT_ID",
                $"{TspName}.trigger.measure.action = {TspName}.ENABLE",
                $"{TspName}.trigger.measure.iv({TspName}.nvbuffer1, {TspName}.nvbuffer2)",
                "digio.writebit(triggerIO, 1)",
                "digio.trigger[triggerIO].mode = 2",
                "digio.trigger[triggerIO].pulsewidth = triggerPulsewidth",
                "digio.trigger[triggerIO].stimulus = trigger.timer[1].EVENT_ID",
                $"{TspName}.source.output = {TspName}.OUTPUT_ON",
                $"{TspName}.trigger.initiate()",
                "waitcomplete()",
                $"{TspName}.source.output = {TspName}.OUTPUT_OFF",
                $"{TspName}.pulser.enable = {TspName}.DISABLE",
                "if print_data == 0 then ",
                "print(\"Strat\")",
                $"for i = 1, {TspName}.nvbuffer1.n do",
                $"print({TspName}.nvbuffer1[i], {TspName}.nvbuffer2[i])",
                "end",
                "print(\"End\")",
                "else",
                "end",
                "end",
            ];
            scripts = scripts.Select(p => $"{p}\r").ToList();
            _commands.ExecuteScript(scripts);
        }
        catch (Exception e)
        {
            var error = _commands.DescribeError(e);
            _commands.Publish(new OutputInfo { Code = e.HResult, Message = error });
            DisableOutput();
        }
    }

    /// <summary>
    /// 配置分段脉冲扫描。
    /// </summary>
    /// <param name="stop">停止运行。</param>
    /// <param name="pulseWidth">脉冲宽度。</param>
    /// <param name="pulsePeriod">脉冲周期。</param>
    /// <param name="pointCount">测量点数量。</param>
    /// <param name="msRangeV">电压测量量程。</param>
    /// <param name="ioPort">输入输出端口号。</param>
    /// <param name="senseMode">测量接线方式。</param>
    /// <param name="nplc">以电源周期数表示的积分时间。</param>
    public void PulseConfigDivScan(double stop, double pulseWidth, double pulsePeriod, int pointCount, double msRangeV,
        int ioPort,
        int senseMode = 0, double nplc = 0.001)
    {
        try
        {
            var pulseWidthTrig = pulseWidth;
            pulseWidth /= 1000000;
            pulsePeriod /= 1000000;
            List<string> scripts =
            [
                "reset()",
                $"{TspName}.reset()"
            ];
            //为何要判断a通道
            if ("a".Equals(Name))
            {
                scripts.AddRange([
                    "trigger.timer[1].reset()",
                    $"trigger.timer[1].count ={(pointCount > 1 ? pointCount - 1 : 1)}",
                    $"trigger.timer[1].delay = {Format(pulsePeriod, "F10")}",
                    "trigger.timer[1].passthrough = false",
                    $"trigger.timer[1].stimulus ={ioPort}",
                    "digio.trigger[3].mode = digio.TRIG_RISING",
                    "trigger.timer[2].reset()",
                    "trigger.timer[2].count = 1",
                    $"trigger.timer[2].delay ={Format(MeasurementDelay, "F10")}",
                    "trigger.timer[2].passthrough = false",
                    "trigger.timer[2].stimulus = trigger.timer[1].EVENT_ID",
                    "trigger.timer[3].reset()",
                    "trigger.timer[3].count = 1",
                    $"trigger.timer[3].delay = {Format(pulseWidth, "F10")}",
                    "trigger.timer[3].passthrough = false",
                    "trigger.timer[3].stimulus = trigger.timer[1].EVENT_ID",
                    $"{TspName}.trigger.count ={pointCount}",
                    $"{TspName}.trigger.arm.stimulus = 0",
                    $"{TspName}.trigger.source.stimulus = trigger.timer[1].EVENT_ID",
                    $"{TspName}.trigger.measure.stimulus = trigger.timer[2].EVENT_ID",
                    $"{TspName}.trigger.endpulse.stimulus = trigger.timer[3].EVENT_ID",
                    $"{TspName}.trigger.endsweep.action = {TspName}.SOURCE_IDLE",
                ]);
                TriggerOut(scripts, pulseWidthTrig);
                TriggerOut(scripts, pulseWidthTrig, 2);
            }

            scripts.AddRange([
                $"{TspName}.source.func = {TspName}.OUTPUT_DCAMPS",
                $"{TspName}.sense ={TspName}.{(senseMode == 0 ? "SENSE_LOCAL" : "SENSE_REMOTE")} ",
                $"{TspName}.source.autorangei = 0",
                $"{TspName}.source.rangei = {Format(stop, "F10")}",
                $"{TspName}.source.leveli = 0.0000000000",
                $"{TspName}.source.limitv = 5.0000000000",
                $"{TspName}.measure.autozero = {TspName}.AUTOZERO_ONCE",
                $"{TspName}.measure.rangei ={Format(stop, "F10")}",
                $"{TspName}.measure.autorangev = 0",
                $"{TspName}.measure.rangev ={Format(msRangeV, "F10")}",
                $"{TspName}.measure.nplc ={Format(nplc, "F10")}",
                $"{TspName}.measure.delay = 0",
                $"{_curBufferName}{Name} = {TspName}.makebuffer({pointCount})",
                $"{_voltBufferName}{Name} = {TspName}.makebuffer({pointCount})",
            ]);
            _commands.ExecuteScript(scripts);
        }
        catch (Exception e)
        {
            _commands.Publish(new OutputInfo(e.HResult, _commands.DescribeError(e)));
            DisableOutput();
        }
    }

    /// <summary>
    /// 执行脉冲扫描测试。
    /// </summary>
    /// <param name="start">起始值。</param>
    /// <param name="stop">停止运行。</param>
    /// <param name="pulseWidth">脉冲宽度。</param>
    /// <param name="pulsePeriod">脉冲周期。</param>
    /// <param name="pointCount">测量点数量。</param>
    /// <param name="rangeV">电压量程。</param>
    /// <param name="triggerIo">输入输出触发编号。</param>
    /// <param name="triggerIm">电流测量触发编号。</param>
    /// <param name="triggerEa">EA 测量触发编号。</param>
    /// <param name="triggerPulseWidth">触发脉冲宽度。</param>
    public void PulseScanTest(double start, double stop, double pulseWidth, double pulsePeriod, int pointCount,
        double rangeV,
        int triggerIo = 1, int triggerIm = 2, int triggerEa = 3, double triggerPulseWidth = 1E-06)
    {
        var rangeCur = Math.Min(10d, stop);
        pulseWidth /= 1000000;
        pulsePeriod /= 1000000;
        var aperture = pulseWidth - MeasurementDelay;
        try
        {
            List<string> scripts =
            [
                $"local starti ={Format(start)}",
                $"local stopi ={Format(stop)}",
                $"local npulse ={pointCount}",
                $"local pulse_period ={Format(pulsePeriod)}",
                $"local pulse_width ={Format(pulseWidth)}",
                $"local meas_aperture ={Format(aperture)}",
                $"local meas_delay ={Format(MeasurementDelay)}",
                $"local triggerIO ={triggerIo}",
                $"local triggerIOIM ={triggerIm}",
                $"local triggerIOEA ={triggerEa}",
                $"local rangev ={Format(rangeV)}",
                $"local rangei ={Format(rangeCur)}",
                "local bias_current =0.0000",
                "local print_data = 0",
                $"local triggerPulsewidth = {Format(triggerPulseWidth)}",
                "sweep_current_level(starti, stopi, npulse, pulse_period, pulse_width, meas_aperture, meas_delay, rangev, rangei, bias_current,triggerIO,triggerIOIM,triggerIOEA,print_data,triggerPulsewidth)",
            ];
            scripts = scripts.Select(p => $"{p}\r").ToList();
            _commands.ExecuteScript(scripts);
        }
        catch (Exception e)
        {
            _commands.Publish(new OutputInfo(e.HResult, _commands.DescribeError(e)));
            DisableOutput();
        }
    }

    /// <summary>
    /// 执行快速脉冲扫描测试。
    /// </summary>
    /// <param name="start">起始值。</param>
    /// <param name="stop">停止运行。</param>
    /// <param name="pulseWidth">脉冲宽度。</param>
    /// <param name="pulsePeriod">脉冲周期。</param>
    /// <param name="pointCount">测量点数量。</param>
    /// <param name="msRangeW">光功率测量量程。</param>
    /// <param name="msRangeV">电压测量量程。</param>
    /// <param name="poOffsetVol">光功率测量使用的偏置电压。</param>
    /// <param name="voltLimit">电压保护上限。</param>
    /// <param name="triggerIo">输入输出触发编号。</param>
    /// <param name="triggerIm">电流测量触发编号。</param>
    /// <param name="triggerPulseWidth">触发脉冲宽度。</param>
    public void PulseScanFastTest(double start, double stop, double pulseWidth, double pulsePeriod, int pointCount,
        double msRangeW, double msRangeV, double poOffsetVol, double voltLimit, int triggerIo = 1, int triggerIm = 2,
        double triggerPulseWidth = 1E-05)
    {
        var stv = Math.Min(10d, stop);
        pulseWidth /= 1000000;
        pulsePeriod /= 1000000;
        var delay = pulseWidth < 5e-05 ? 5e-06 : MeasurementDelay;
        var aperture = pulseWidth - delay;
        try
        {
            List<string> scripts =
            [
                $"local starti ={Format(start)}",
                $"local stopi ={Format(stop)}",
                $"local npulse ={pointCount}",
                $"local pulse_period ={Format(pulsePeriod)}",
                $"local pulse_width ={Format(pulseWidth)}",
                $"local meas_aperture ={Format(aperture)}",
                $"local meas_delay ={Format(delay)}",
                $"local triggerIO ={triggerIo}",
                $"local triggerIOIM ={triggerIm}",
                "local triggerIOEA =1",
                "local rangev =20",
                $"local rangei ={Format(stv)}",
                "local bias_current = 0.0000",
                "local print_data = 0",
                $"local triggerPulsewidth ={Format(triggerPulseWidth)}",
                "sweep_current_level(starti, stopi, npulse, pulse_period, pulse_width, meas_aperture, meas_delay, rangev, rangei, bias_current,triggerIO,triggerIOIM,triggerIOEA,print_data,triggerPulsewidth)",
            ];
            scripts = scripts.Select(p => $"{p}\r").ToList();
            _commands.ExecuteScript(scripts);
        }
        catch (Exception e)
        {
            _commands.Publish(new OutputInfo(e.HResult, _commands.DescribeError(e)));
            DisableOutput();
        }
    }


    /// <summary>
    /// 按脉冲或直流模式配置电流输出。
    /// </summary>
    /// <param name="options">配置选项。</param>
    public void DirectCurOutPulseOrDc(DirectCurOutPulseOption options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var dcCurrent = options.DcCurVal / 1000;
        var pulseWidth = options.PulseWidth / 1000000;
        var pulsePeriod = options.PulsePeriod / 1000000;
        try
        {
            List<string> scripts = [];
            if (options.TriggerOff.Count > 0)
                scripts.AddRange(options.TriggerOff.Select(TriggerOff));
            scripts.AddRange([
                $"{TspName}.source.func={TspName}.OUTPUT_DCAMPS",
                $"{TspName}.source.autorangei = 0",
                $"{TspName}.source.rangei ={Format(dcCurrent, "F10")}",
                $"{TspName}.source.leveli ={Format(dcCurrent, "F10")}",
                $"{TspName}.source.limitv ={Format(options.VoltageLimit, "F9")}",
                $"{TspName}.measure.autozero ={TspName}.AUTOZERO_ONCE",
                $"{TspName}.measure.autorangev = 0",
                $"{TspName}.measure.rangev = {Format(options.VoltageLimit, "F9")}",
                $"{TspName}.measure.nplc = {Format(options.Nplc, "F5")}",
                $"{TspName}.trigger.source.lineari({Format(dcCurrent, "F10")},{Format(dcCurrent, "F10")},1)",
                $"{TspName}.trigger.source.limitv ={Format(options.VoltageLimit, "F9")}",
                $"{TspName}.trigger.measure.action = 1",
                $"{TspName}.trigger.measure.iv({_curBufferName}{Name},{_voltBufferName}{Name})",
                $"{TspName}.trigger.endpulse.action = 1",
                $"{TspName}.trigger.endsweep.action ={TspName}.SOURCE_IDLE",
            ]);
            if (options.TriggerOut.Count > 0)
                options.TriggerOut.ForEach(p => TriggerOut(scripts, pulseWidth, p));

            // #region b通道逻辑
            //
            //     scripts.AddRange([
            //     "digio.trigger[10].stimulus = trigger.timer[5].EVENT_ID",
            //     "digio.trigger[11].stimulus = trigger.timer[5].EVENT_ID"
            //     ]);
            // #endregion

            scripts.AddRange([
                $"trigger.timer[{options.SourceTimerIndex}].reset()",
                $"trigger.timer[{options.SourceTimerIndex}].count = 0",
                $"trigger.timer[{options.SourceTimerIndex}].delay = {Format(pulsePeriod, "F10")}",
                $"trigger.timer[{options.SourceTimerIndex}].passthrough = true",
                $"trigger.timer[{options.SourceTimerIndex}].stimulus = {TspName}.trigger.ARMED_EVENT_ID",

                $"trigger.timer[{options.MeasureTimerIndex}].reset()",
                $"trigger.timer[{options.MeasureTimerIndex}].count = 1",
                $"trigger.timer[{options.MeasureTimerIndex}].delay = {Format(MeasurementDelay, "F10")}",
                $"trigger.timer[{options.MeasureTimerIndex}].passthrough = false",
                $"trigger.timer[{options.MeasureTimerIndex}].stimulus = trigger.timer[{options.SourceTimerIndex}].EVENT_ID",

                $"trigger.timer[{options.EndPulseTimerIndex}].reset()",
                $"trigger.timer[{options.EndPulseTimerIndex}].count = 1",
                $"trigger.timer[{options.EndPulseTimerIndex}].delay = {Format(pulsePeriod, "F10")}",
                $"trigger.timer[{options.EndPulseTimerIndex}].passthrough = false",
                $"trigger.timer[{options.EndPulseTimerIndex}].stimulus = trigger.timer[{options.SourceTimerIndex}].EVENT_ID",

                $"{TspName}.trigger.arm.stimulus =0",
                $"{TspName}.trigger.source.stimulus = trigger.timer[{options.SourceTimerIndex}].EVENT_ID",
                $"{TspName}.trigger.measure.stimulus = trigger.timer[{options.MeasureTimerIndex}].EVENT_ID",
                $"{TspName}.trigger.endpulse.stimulus = trigger.timer[{options.EndPulseTimerIndex}].EVENT_ID",

                $"{TspName}.trigger.source.action = 1",
                $"{TspName}.source.output = 1",
                $"{TspName}.trigger.initiate()",
            ]);
            _commands.ExecuteScript(scripts);
        }
        catch (Exception e)
        {
            _commands.Publish(new OutputInfo(e.HResult, _commands.DescribeError(e)));
        }
    }

    /// <summary>
    /// 将数值转换为界面或协议要求的文本。
    /// </summary>
    /// <param name="value">待处理的值。</param>
    /// <param name="format">值的输出格式。</param>
    /// <returns>按当前格式生成的显示文本。</returns>
    private static string Format(double value, string format = "G17") =>
        value.ToString(format, CultureInfo.InvariantCulture);
}
