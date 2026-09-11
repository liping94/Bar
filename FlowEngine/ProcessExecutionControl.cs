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
    /// <exception cref="InvalidOperationException">
    /// 流程尚未启动或已经处于终止状态时抛出。
    /// </exception>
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
    /// <exception cref="InvalidOperationException">
    /// 流程尚未启动或已经处于终止状态时抛出。
    /// </exception>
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

    internal void MarkCompleted()
    {
        lock (_syncRoot)
        {
            SetStateLocked(FlowExecutionState.Completed);
        }
    }

    internal void MarkCancelled()
    {
        lock (_syncRoot)
        {
            SetStateLocked(FlowExecutionState.Cancelled);
        }
    }

    internal void MarkFailed()
    {
        lock (_syncRoot)
        {
            SetStateLocked(FlowExecutionState.Failed);
        }
    }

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

    private void EnsureNotTerminal()
    {
        if (_state is FlowExecutionState.Completed
            or FlowExecutionState.Cancelled
            or FlowExecutionState.Failed)
        {
            throw new InvalidOperationException(
                $"流程已经处于终止状态 {_state}。");
        }
    }

    private void SetStateLocked(FlowExecutionState newState)
    {
        if (_state == newState)
        {
            return;
        }

        _state = newState;
        StateChanged?.Invoke(this, newState);
    }

    private static TaskCompletionSource<bool> CreateCompletedSignal()
    {
        var source = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        source.TrySetResult(true);
        return source;
    }
}
