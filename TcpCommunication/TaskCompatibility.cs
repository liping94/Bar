namespace TcpCommunication;

/// <summary>
/// 提供 .NET Standard 2.0 中缺少的可取消任务等待能力。
/// </summary>
internal static class TaskCompatibility
{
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
