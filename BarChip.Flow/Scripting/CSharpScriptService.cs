using System.Collections.Concurrent;
using System.Reflection;
using FlowEngine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using BarChip.Hardware.Abstractions;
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
    private readonly ConcurrentDictionary<string, ScriptRunner<object>> _compiled = new(StringComparer.Ordinal);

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
                typeof(BarChip.Common.Models.SimpleConditionItem).Assembly, typeof(ITcpCommunicationClient).Assembly }
                .Concat(references).Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location)).Distinct())
            .WithImports("System", "System.Collections.Generic", "System.Linq", "System.Threading", "System.Threading.Tasks", "FlowEngine",
                "BarChip.Hardware.Abstractions", "Instrument.Interfaces", "Spectrometer.Interfaces", "TcpCommunication");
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
        return
        [
           .. Create(source).Compile(cancellationToken)
              .Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
              .Select(d =>
              {
                 var span = d.Location.GetLineSpan();
                 return new FlowScriptDiagnostic(d.GetMessage(), d.Severity == DiagnosticSeverity.Error,
                    span.StartLinePosition.Line + 1, span.StartLinePosition.Character + 1,
                    span.EndLinePosition.Line + 1, span.EndLinePosition.Character + 1);
              })
        ];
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
        if (!_compiled.TryGetValue(source, out var runner))
        {
            runner = Create(source).CreateDelegate(cancellationToken);
            if (_compiled.Count >= 64) _compiled.Clear();
            _compiled.TryAdd(source, runner);
        }
        await runner(new FlowScriptGlobals
        {
            Context = context, Parameters = parameters, CancellationToken = cancellationToken, Hardware = _hardware
        }, cancellationToken).ConfigureAwait(false);
    }
}
