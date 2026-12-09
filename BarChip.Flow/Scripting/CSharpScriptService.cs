using System.Collections.Concurrent;
using System.Reflection;
using FlowEngine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using BarChip.Flow.Operation;
using BarChip.Hardware.Abstractions;
using BarChip.Hardware.Core.Interfaces;
using BarChip.Switches.Interfaces;
using Instrument.Interfaces;
using Spectrometer.Interfaces;
using TcpCommunication;

namespace BarChip.Flow.Scripting;

public sealed class FlowScriptGlobals
{
    /// <summary>
    /// 执行上下文。
    /// </summary>
    public IProcessContext Context { get; init; } = null!;
    /// <summary>
    /// 配置参数。
    /// </summary>
    public IReadOnlyDictionary<string, object?> Parameters { get; init; } = null!;
    /// <summary>
    /// 用于取消操作的令牌。
    /// </summary>
    public CancellationToken CancellationToken { get; init; }
    /// <summary>
    /// 硬件访问服务。
    /// </summary>
    public IStationHardware Hardware { get; init; } = UnavailableStationHardware.Instance;

    /// <summary>工位脚本的本次运行数据，包含测试条件、当前测量点和结果。</summary>
    public OperationRunData Run => Context.GetData<OperationRunData>();

    /// <summary>按 Key 解析系统配置中的自定义文件路径，自动填充当前 Bar、工位、Chip 与测点索引。</summary>
    public string ResolveFilePath(
        string key,
        int? actionIndex = null,
        IReadOnlyDictionary<string, object?>? extras = null,
        bool applyConflictPolicy = true,
        bool ensureDirectory = true)
        => Context.ResolveFilePath(key, actionIndex, extras, applyConflictPolicy, ensureDirectory);

    /// <summary>使用当前工位和取消令牌申请设备。脚本须在 using 作用域内使用所取得的租约。</summary>
    public Task<IStationDevicesLease> AcquireDevicesAsync(params StationDeviceRequest[] requests)
        => Hardware.AcquireAsync(Context, requests, CancellationToken);
}

/// <summary>
/// 脚本编译诊断信息。
/// </summary>
/// <param name="Message">提示或日志消息。</param>
/// <param name="IsError">是否为错误提示。</param>
/// <param name="StartLine">诊断起始位置的行号。</param>
/// <param name="StartColumn">诊断起始位置的列号。</param>
/// <param name="EndLine">诊断结束位置的行号。</param>
/// <param name="EndColumn">诊断结束位置的列号。</param>
public sealed record FlowScriptDiagnostic(string Message, bool IsError,
    int StartLine, int StartColumn, int EndLine, int EndColumn);

/// <summary>
/// C# 编译与进程内执行；检查不会执行代码。取消由脚本协作响应。
/// </summary>
public sealed class CSharpScriptService
{
    private readonly ScriptOptions _options;
    private readonly IStationHardware _hardware;
    private sealed record Compilation(Script<object> Script, IReadOnlyList<FlowScriptDiagnostic> Diagnostics)
    {
        public Lazy<ScriptRunner<object>> Runner { get; } = new(() => Script.CreateDelegate(), LazyThreadSafetyMode.ExecutionAndPublication);
    }
    private readonly ConcurrentDictionary<string, Lazy<Compilation>> _compiled = new(StringComparer.Ordinal);
    private readonly object _cacheLock = new();
    private readonly Queue<string> _cacheOrder = new();

    private Compilation GetCompilation(string source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Lazy<Compilation> entry;
        lock (_cacheLock)
        {
            if (!_compiled.TryGetValue(source, out entry!))
            {
                while (_cacheOrder.Count >= 64) _compiled.TryRemove(_cacheOrder.Dequeue(), out _);
                entry = new(() =>
                {
                    var script = Create(source);
                    var diagnostics = script.Compile(token).Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning).Select(d =>
                    {
                        var span = d.Location.GetLineSpan();
                        return new FlowScriptDiagnostic(d.GetMessage(), d.Severity == DiagnosticSeverity.Error,
                            span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1,
                            span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1);
                    }).ToArray();
                    return new Compilation(script, diagnostics);
                }, LazyThreadSafetyMode.ExecutionAndPublication);
                _compiled[source] = entry; _cacheOrder.Enqueue(source);
            }
        }
        try { var result = entry.Value; token.ThrowIfCancellationRequested(); return result; }
        catch { _compiled.TryRemove(new KeyValuePair<string, Lazy<Compilation>>(source, entry)); throw; }
    }

    /// <summary>
    /// 初始化 CSharpScriptService 实例。
    /// </summary>
    /// <param name="references">可用引用集合或引用查询回调。</param>
    public CSharpScriptService(params Assembly[] references) : this(UnavailableStationHardware.Instance, references) { }

    /// <summary>
    /// 初始化 CSharpScriptService 实例。
    /// </summary>
    /// <param name="hardware">硬件访问服务。</param>
    /// <param name="references">可用引用集合或引用查询回调。</param>
    public CSharpScriptService(IStationHardware hardware, params Assembly[] references)
    {
        _hardware = hardware ?? throw new ArgumentNullException(nameof(hardware));
        _options = ScriptOptions.Default
            .AddReferences(new[] { typeof(IProcessContext).Assembly, typeof(FlowScriptGlobals).Assembly,
                typeof(IStationHardware).Assembly, typeof(ISourceMeter).Assembly, typeof(ISpectrometer).Assembly,
                typeof(IInstrument).Assembly, typeof(IOpticalSwitch).Assembly,
                typeof(Common.Models.SimpleConditionItem).Assembly, typeof(ITcpCommunicationClient).Assembly }
                .Concat(references).Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location)).Distinct())
            .WithImports("System", "System.Collections.Generic", "System.Linq", "System.Threading", "System.Threading.Tasks", "FlowEngine",
                "BarChip.Flow.Operation", "BarChip.Common.Models", "BarChip.Common.Enums",
                "BarChip.Hardware.Abstractions", "BarChip.Hardware.Core.Interfaces", "BarChip.Switches.Interfaces",
                "Instrument.Interfaces", "Spectrometer.Interfaces", "TcpCommunication");
    }

    /// <summary>
    /// 为脚本配置引用、导入和流程上下文类型。
    /// </summary>
    /// <param name="source">数据来源。</param>
    /// <returns>完成引用和运行上下文配置的 C# 脚本。</returns>
    private Script<object> Create(string source) => CSharpScript.Create(source, _options, typeof(FlowScriptGlobals));

    /// <summary>
    /// 编译脚本并返回诊断，不执行脚本内容。
    /// </summary>
    /// <param name="source">数据来源。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>脚本编译诊断信息集合。</returns>
    public IReadOnlyList<FlowScriptDiagnostic> Check(string source, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(source))
            return [new FlowScriptDiagnostic("脚本不能为空。", true, 1, 1, 1, 1)];
        return GetCompilation(source, cancellationToken).Diagnostics;
    }

    /// <summary>
    /// 使用指定流程上下文和参数执行 C# 脚本。
    /// </summary>
    /// <param name="source">数据来源。</param>
    /// <param name="context">执行上下文。</param>
    /// <param name="parameters">配置参数。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public async Task ExecuteAsync(string source, IProcessContext context,
        IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var runner = GetCompilation(source, cancellationToken).Runner.Value;
        await runner(new FlowScriptGlobals
        {
            Context = context, Parameters = parameters, CancellationToken = cancellationToken, Hardware = _hardware
        }, cancellationToken).ConfigureAwait(false);
    }
}
