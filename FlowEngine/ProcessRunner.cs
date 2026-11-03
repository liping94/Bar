namespace FlowEngine;

/// <summary>
/// 按工位和 Action 定义顺序执行一个强类型流程实例。
/// </summary>
/// <typeparam name="TData">流程业务数据类型。</typeparam>
public sealed class ProcessRunner<TData>
    where TData : class
{
    private readonly ProcessDefinition _definition;
    private readonly IFlowLogger _logger;
    private int _hasStarted;

    /// <summary>
    /// 初始化流程执行器。
    /// </summary>
    /// <param name="definition">要执行的流程定义。</param>
    /// <param name="logger">可选的流程日志记录器。</param>
    public ProcessRunner(
        ProcessDefinition definition,
        IFlowLogger? logger = null)
    {
        if (definition == null)
        {
            throw new ArgumentNullException(nameof(definition));
        }

        ValidateDefinition(definition);
        _definition = definition;
        _logger = logger ?? NullFlowLogger.Instance;
        Control = new ProcessExecutionControl();
    }

    /// <summary>
    /// 获取当前流程实例的暂停、继续和终止控制器。
    /// </summary>
    public ProcessExecutionControl Control { get; }

    /// <summary>
    /// 使用调用方提供的业务数据对象执行流程。
    /// </summary>
    /// <param name="data">当前流程实例的业务数据对象。所有 Action 共享此对象， 但不同流程实例必须使用不同的数据对象。</param>
    /// <param name="cancellationToken">外部终止令牌。</param>
    /// <returns>流程执行结果。</returns>
    public async Task<ProcessExecutionResult<TData>> RunAsync(
        TData data,
        CancellationToken cancellationToken = default)
    {
        if (data == null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        if (Interlocked.Exchange(ref _hasStarted, 1) != 0)
        {
            throw new InvalidOperationException(
                "一个 ProcessRunner 只能执行一次。");
        }

        var startedAt = DateTimeOffset.Now;

        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            Control.CancellationToken,
            cancellationToken);
        var executionToken = linkedCancellation.Token;

        try
        {
            executionToken.ThrowIfCancellationRequested();
            Control.MarkRunning();
            Log(FlowLogLevel.Information, $"流程“{_definition.Name}”开始执行。");

            foreach (var station in _definition.Stations)
            {
                await Control.WaitIfPausedAsync(executionToken)
                    .ConfigureAwait(false);
                executionToken.ThrowIfCancellationRequested();

                Log(
                    FlowLogLevel.Information,
                    $"工位“{station.Name}”开始执行，Action 数量：{station.Actions.Count}。");

                foreach (var action in station.Actions)
                {
                    if (Control.IsEndRequested) break;
                    await ExecuteActionAsync(action).ConfigureAwait(false);
                }

                // 正常收尾独立于普通步骤；异常和取消会直接退出，不进入此处。
                if (station.CompletionAction is { } completion)
                    await ExecuteActionAsync(completion).ConfigureAwait(false);

                if (Control.IsEndRequested) break;

                Log(FlowLogLevel.Information, $"工位“{station.Name}”执行完成。");

                async Task ExecuteActionAsync(IFlowAction action)
                {
                    await Control.WaitIfPausedAsync(executionToken)
                        .ConfigureAwait(false);
                    executionToken.ThrowIfCancellationRequested();

                    var context = new ProcessContext<TData>(
                        _definition,
                        station,
                        action,
                        data,
                        _definition.CommonSettingsValue,
                        station.SettingsValue,
                        Control,
                        _logger);

                    Log(
                        FlowLogLevel.Debug,
                        $"Action“{action.Name}”（{action.GetType().Name}）开始执行。");

                    try
                    {
                        await action.ExecuteAsync(context, executionToken)
                            .ConfigureAwait(false);
                        executionToken.ThrowIfCancellationRequested();
                    }
                    catch (OperationCanceledException) when (
                        executionToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        throw new FlowActionExecutionException(
                            _definition.Name,
                            station.Name,
                            action,
                            exception);
                    }

                    Log(
                        FlowLogLevel.Debug,
                        $"Action“{action.Name}”执行完成。");
                }

            }

            executionToken.ThrowIfCancellationRequested();
            if (Control.IsEndRequested)
            {
                Control.MarkEndedEarly();
                Log(FlowLogLevel.Information, $"流程“{_definition.Name}”提前结束：{Control.EndReason}");
                return CreateResult(startedAt, FlowExecutionState.EndedEarly, data);
            }

            Control.MarkCompleted();
            Log(FlowLogLevel.Information, $"流程“{_definition.Name}”执行完成。");

            return CreateResult(
                startedAt,
                FlowExecutionState.Completed,
                data);
        }
        catch (OperationCanceledException) when (executionToken.IsCancellationRequested)
        {
            Control.MarkCancelled();
            Log(FlowLogLevel.Warning, $"流程“{_definition.Name}”已终止。");

            return CreateResult(
                startedAt,
                FlowExecutionState.Cancelled,
                data);
        }
        catch (Exception exception)
        {
            Control.MarkFailed();
            Log(
                FlowLogLevel.Error,
                $"流程“{_definition.Name}”执行失败。",
                exception);

            return CreateResult(
                startedAt,
                FlowExecutionState.Failed,
                data,
                exception);
        }
    }

    /// <summary>
    /// 创建操作结果。
    /// </summary>
    /// <param name="startedAt">执行开始时间。</param>
    /// <param name="state">运行状态。</param>
    /// <param name="data">运行数据。</param>
    /// <param name="error">错误信息。</param>
    /// <returns>本次流程的最终状态、运行数据和异常信息。</returns>
    private ProcessExecutionResult<TData> CreateResult(
        DateTimeOffset startedAt,
        FlowExecutionState state,
        TData data,
        Exception? error = null)
    {
        return new ProcessExecutionResult<TData>(
            _definition.Name,
            state,
            startedAt,
            DateTimeOffset.Now,
            data,
            error) { EndReason = state == FlowExecutionState.EndedEarly ? Control.EndReason : null };
    }

    /// <summary>
    /// 记录一条运行日志。
    /// </summary>
    /// <param name="level">日志级别。</param>
    /// <param name="message">提示或日志消息。</param>
    /// <param name="exception">本次操作的异常。</param>
    private void Log(
        FlowLogLevel level,
        string message,
        Exception? exception = null)
    {
        _logger.Log(new FlowLogEntry(DateTimeOffset.Now, level, message, exception));
    }

    /// <summary>
    /// 验证配置定义。
    /// </summary>
    /// <param name="definition">配置定义。</param>
    private static void ValidateDefinition(ProcessDefinition definition)
    {
        if (definition.Stations.Count == 0)
        {
            throw new ArgumentException(
                "流程至少需要一个工位。",
                nameof(definition));
        }

        foreach (var station in definition.Stations)
        {
            if (station.Actions.Count == 0 && station.CompletionAction is null)
            {
                throw new ArgumentException(
                    $"工位“{station.Name}”至少需要一个 Action。",
                    nameof(definition));
            }

            if (station.Actions.Any(action => action is null))
            {
                throw new ArgumentException(
                    $"工位“{station.Name}”包含 null Action。",
                    nameof(definition));
            }
        }
    }
}
