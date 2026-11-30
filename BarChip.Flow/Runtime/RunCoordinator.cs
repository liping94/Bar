namespace BarChip.Flow.Runtime;

/// <summary>所有运行入口共用的退出屏障。租约必须覆盖结果提交、导出和 finally 清理。</summary>
public sealed class RunCoordinator
{
    public static RunCoordinator Shared { get; } = new();
    private readonly object _sync = new();
    private readonly HashSet<Registration> _runs = new();
    private bool _stopping;
    public event EventHandler<EventArgs>? ActivityChanged;
    public bool HasActiveRuns { get { lock (_sync) return _runs.Count != 0; } }
    public bool IsStopping { get { lock (_sync) return _stopping; } }

    public IDisposable Register(Action requestStop)
    {
        Registration run;
        lock (_sync)
        {
            if (_stopping) throw new InvalidOperationException("应用正在退出，不能开始新的任务。");
            run = new Registration(this, requestStop);
            _runs.Add(run);
        }
        ActivityChanged?.Invoke(this, EventArgs.Empty);
        return run;
    }

    /// <summary>由窗口 Closing 调用，等待期间必须保持 Dispatcher 可用。</summary>
    public async Task StopAsync()
    {
        Registration[] runs;
        lock (_sync) { _stopping = true; runs = _runs.ToArray(); }
        var errors = new List<Exception>();
        foreach (var run in runs)
            try { run.Stop(); } catch (Exception ex) { errors.Add(ex); }
        await Task.WhenAll(runs.Select(r => r.Completion.Task));
        if (errors.Count > 0) throw new AggregateException("停止回调执行失败，运行任务已完成收尾。", errors);
    }

    private sealed class Registration(RunCoordinator owner, Action stop) : IDisposable
    {
        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Stop() => stop();
        public void Dispose()
        {
            bool removed;
            lock (owner._sync) { removed = owner._runs.Remove(this); Completion.TrySetResult(); }
            if (removed) owner.ActivityChanged?.Invoke(owner, EventArgs.Empty);
        }
    }
}
