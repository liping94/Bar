namespace FlowEngine;

/// <summary>
/// 控制一个流程实例的暂停、继续和终止。
/// </summary>
public sealed class ProcessExecutionControl
{
    private readonly object _syncRoot = new();
    private readonly CancellationTokenSource _stopSource = new();
    private TaskCompletionSource<bool> _resumeSignal = CreateCompletedSignal();
    private FlowExecutionState _state = FlowExecutionState.Created;
    private string? _endReason;

    /// <summary>结束请求属于当前 Runner，不随每个节点上下文的创建而重置。</summary>
    public bool IsEndRequested { get { lock (_syncRoot) return _endReason is not null; } }

    /// <summary>第一次主动结束请求的原因。</summary>
    public string? EndReason { get { lock (_syncRoot) return _endReason; } }

    internal void RequestEnd(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("请填写提前结束原因。", nameof(reason));
        lock (_syncRoot)
        {
            EnsureNotTerminal();
            // 第一次请求决定本轮结束原因；保留停止令牌，让取消和故障仍有正常的优先级。
            _endReason ??= reason.Trim();
        }
    }

    internal void MarkEndedEarly()
    {
        lock (_syncRoot) SetStateLocked(FlowExecutionState.EndedEarly);
    }

    /// <summary>
    /// 获取当前执行状态。
    /// </summary>
    public FlowExecutionState State
    {
        get
        {
            lock (_syncRoot)
            {
                return _state;
            }
        }
    }

    /// <summary>
    /// 获取调用 <see cref="Stop" /> 后会被取消的令牌。
    /// </summary>
    public CancellationToken CancellationToken => _stopSource.Token;

    /// <summary>
    /// 在执行状态发生变化后触发。
    /// </summary>
    public event EventHandler<FlowExecutionState>? StateChanged;

    /// <summary>
    /// 请求协作式暂停。
    /// </summary>
    public void Pause()
    {
        lock (_syncRoot)
        {
            EnsureNotTerminal();

            if (_state == FlowExecutionState.Created)
            {
                throw new InvalidOperationException(
                    "流程尚未启动，不能暂停。");
            }

            if (_state is FlowExecutionState.Paused or FlowExecutionState.Stopping)
            {
                return;
            }

            _resumeSignal = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            SetStateLocked(FlowExecutionState.Paused);
        }
    }

    /// <summary>
    /// 解除协作式暂停。
    /// </summary>
    public void Resume()
    {
        lock (_syncRoot)
        {
            EnsureNotTerminal();

            if (_state == FlowExecutionState.Created)
            {
                throw new InvalidOperationException(
                    "流程尚未启动，不能继续。");
            }

            if (_state != FlowExecutionState.Paused)
            {
                return;
            }

            _resumeSignal.TrySetResult(true);
            SetStateLocked(FlowExecutionState.Running);
        }
    }

    /// <summary>
    /// 请求协作式终止流程。
    /// </summary>
    public void Stop()
    {
        lock (_syncRoot)
        {
            if (_state is FlowExecutionState.Completed
                or FlowExecutionState.EndedEarly
                or FlowExecutionState.Cancelled
                or FlowExecutionState.Failed)
            {
                return;
            }

            _resumeSignal.TrySetResult(true);
            SetStateLocked(FlowExecutionState.Stopping);
            _stopSource.Cancel();
        }
    }

    /// <summary>
    /// 将流程状态标记为运行中。
    /// </summary>
    internal void MarkRunning()
    {
        lock (_syncRoot)
        {
            if (_state != FlowExecutionState.Created)
            {
                throw new InvalidOperationException(
                    $"流程不能从 {_state} 状态启动。");
            }

            SetStateLocked(FlowExecutionState.Running);
        }
    }

    /// <summary>
    /// 将流程状态标记为已完成。
    /// </summary>
    internal void MarkCompleted()
    {
        lock (_syncRoot)
        {
            SetStateLocked(FlowExecutionState.Completed);
        }
    }

    /// <summary>
    /// 将流程状态标记为已取消。
    /// </summary>
    internal void MarkCancelled()
    {
        lock (_syncRoot)
        {
            SetStateLocked(FlowExecutionState.Cancelled);
        }
    }

    /// <summary>
    /// 将流程状态标记为失败。
    /// </summary>
    internal void MarkFailed()
    {
        lock (_syncRoot)
        {
            SetStateLocked(FlowExecutionState.Failed);
        }
    }

    /// <summary>
    /// 等待暂停状态解除，并响应取消请求。
    /// </summary>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    internal async Task WaitIfPausedAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Task waitTask;
            lock (_syncRoot)
            {
                if (_state != FlowExecutionState.Paused)
                {
                    return;
                }

                waitTask = _resumeSignal.Task;
            }

            await waitTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 检查流程是否尚未进入终止状态。
    /// </summary>
    private void EnsureNotTerminal()
    {
        if (_state is FlowExecutionState.Completed
            or FlowExecutionState.EndedEarly
            or FlowExecutionState.Cancelled
            or FlowExecutionState.Failed)
        {
            throw new InvalidOperationException(
                $"流程已经处于终止状态 {_state}。");
        }
    }

    /// <summary>
    /// 设置受锁保护的状态。
    /// </summary>
    /// <param name="newState">需要发布的新状态。</param>
    private void SetStateLocked(FlowExecutionState newState)
    {
        if (_state == newState)
        {
            return;
        }

        _state = newState;
        StateChanged?.Invoke(this, newState);
    }

    /// <summary>
    /// 创建初始已完成的异步等待信号。
    /// </summary>
    /// <returns>已经完成的异步等待信号。</returns>
    private static TaskCompletionSource<bool> CreateCompletedSignal()
    {
        var source = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        source.TrySetResult(true);
        return source;
    }
}
