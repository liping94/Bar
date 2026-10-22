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

namespace BarChip.Flow;

public sealed class FlowScriptGlobals
{
    public IProcessContext Context { get; init; } = null!;
    public IReadOnlyDictionary<string, object?> Parameters { get; init; } = null!;
    public CancellationToken CancellationToken { get; init; }
    public IStationHardware Hardware { get; init; } = UnavailableStationHardware.Instance;
}

public sealed record FlowScriptDiagnostic(string Message, bool IsError,
    int StartLine, int StartColumn, int EndLine, int EndColumn);

/// <summary>C# 编译与进程内执行；检查不会执行代码。取消由脚本协作响应。</summary>
public sealed class CSharpScriptService
{
    private readonly ScriptOptions _options;
    private readonly IStationHardware _hardware;
    private readonly ConcurrentDictionary<string, ScriptRunner<object>> _compiled = new(StringComparer.Ordinal);

    public CSharpScriptService(params Assembly[] references) : this(UnavailableStationHardware.Instance, references) { }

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

    private Script<object> Create(string source) => CSharpScript.Create(source, _options, typeof(FlowScriptGlobals));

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
