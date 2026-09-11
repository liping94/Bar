namespace FlowEngine;

/// <summary>
/// 提供 .NET Standard 2.0 没有的可取消任务等待能力。
/// </summary>
internal static class TaskExtensions
{
    /// <summary>
    /// 等待任务完成，或在取消令牌触发后结束等待。
    /// </summary>
    /// <param name="task">要等待的任务。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>表示等待过程的异步任务。</returns>
    public static async Task WaitAsync(
        this Task task,
        CancellationToken cancellationToken)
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
        var cancellationSource =
            new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

        using (cancellationToken.Register(
            () => cancellationSource.TrySetResult(true)))
        {
            await Task.WhenAny(task, cancellationSource.Task)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            await task.ConfigureAwait(false);
        }
    }
}
