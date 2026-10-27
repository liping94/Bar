namespace TcpCommunication;

/// <summary>
/// 提供 .NET Standard 2.0 中缺少的可取消任务等待能力。
/// </summary>
internal static class TaskCompatibility
{
    /// <summary>
    /// 等待任务完成或取消。
    /// </summary>
    /// <param name="task">需要等待的异步任务。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>表示异步操作完成的任务。</returns>
    public static async Task WaitAsync(Task task, CancellationToken cancellationToken)
    {
        if (task == null)
        {
            throw new ArgumentNullException(nameof(task));
        }

        if (!cancellationToken.CanBeCanceled || task.IsCompleted)
        {
            await task.ConfigureAwait(false);
            return;
        }

        var signal = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using (cancellationToken.Register(() => signal.TrySetResult(true)))
        {
            await Task.WhenAny(task, signal.Task).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            await task.ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 等待任务完成或取消。
    /// </summary>
    /// <param name="task">需要等待的异步任务。</param>
    /// <param name="cancellationToken">用于取消操作的令牌。</param>
    /// <returns>异步返回转换或读取到的指定类型对象。</returns>
    public static async Task<T> WaitAsync<T>(
        Task<T> task,
        CancellationToken cancellationToken)
    {
        if (task == null)
        {
            throw new ArgumentNullException(nameof(task));
        }

        if (!cancellationToken.CanBeCanceled || task.IsCompleted)
        {
            return await task.ConfigureAwait(false);
        }

        var signal = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using (cancellationToken.Register(() => signal.TrySetResult(true)))
        {
            await Task.WhenAny(task, signal.Task).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return await task.ConfigureAwait(false);
        }
    }
}
