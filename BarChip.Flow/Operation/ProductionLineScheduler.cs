using System.Runtime.ExceptionServices;
using BarChip.Hardware.Abstractions;

namespace BarChip.Flow.Operation;

/// <summary>按物料顺序启动轮次，并为每个工位保留一个在制物料的位置。</summary>
public sealed class ProductionLineScheduler(ILineMaterialController controller, IReadOnlyList<Guid> stationIds,
    Func<CancellationToken, Task> waitIfPaused)
{
    private readonly Guid[] _stationIds = stationIds.ToArray();

    public async Task RunAsync<TBar>(IReadOnlyList<TBar> bars, Func<TBar, BarRoute, CancellationToken, Task> runBar,
        CancellationToken cancellationToken)
    {
        if (_stationIds.Length == 0)
            throw new InvalidOperationException("依次测试至少需要一个工位。");

        cancellationToken.ThrowIfCancellationRequested();
        await waitIfPaused(cancellationToken);
        await controller.PrepareAsync(_stationIds, cancellationToken);

        using var batch = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = batch.Token;
        var positions = _stationIds.Select(_ => new SemaphoreSlim(1, 1)).ToArray();
        var route = new BarRoute(controller, _stationIds, positions, waitIfPaused);
        var runs = new List<Task>();
        ExceptionDispatchInfo? failure = null;
        try
        {
            foreach (var bar in bars)
            {
                // 顺序领取首工位，避免后面的 Bar 抢先。首工位在交接的腾空确认时释放。
                await positions[0].WaitAsync(token);
                token.ThrowIfCancellationRequested();
                runs.Add(RunBarAsync(bar));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch
        {
            batch.Cancel();
            throw;
        }
        finally
        {
            // 等所有工位和在途搬运退出，才释放本批次位置；旧回调不会影响下一批。
            try { await Task.WhenAll(runs); }
            finally { foreach (var position in positions) position.Dispose(); }
        }
        failure?.Throw();
        cancellationToken.ThrowIfCancellationRequested();

        async Task RunBarAsync(TBar bar)
        {
            try { await runBar(bar, route, token); }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested
                    && Interlocked.CompareExchange(ref failure, ExceptionDispatchInfo.Capture(ex), null) is null)
                    batch.Cancel();
            }
        }
    }

    public sealed class BarRoute
    {
        private readonly ILineMaterialController _controller;
        private readonly Guid[] _stations;
        private readonly SemaphoreSlim[] _positions;
        private readonly Func<CancellationToken, Task> _waitIfPaused;

        internal BarRoute(ILineMaterialController controller, Guid[] stations, SemaphoreSlim[] positions,
            Func<CancellationToken, Task> waitIfPaused)
        {
            _controller = controller;
            _stations = stations;
            _positions = positions;
            _waitIfPaused = waitIfPaused;
        }

        /// <summary>首工位已分配给本根 Bar。后续工位先预留，再等设备接料和到位确认。</summary>
        public async Task RunAsync(LineMaterial material, Func<int, Task> testStation, CancellationToken cancellationToken)
        {
            await WaitCanReceiveAsync(_stations[0], cancellationToken);
            await _controller.LoadAsync(material, _stations[0], cancellationToken);
            for (var index = 0; index < _stations.Length; index++)
            {
                await _waitIfPaused(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                await testStation(index);
                if (index + 1 < _stations.Length)
                    await TransferAsync(material, index, cancellationToken);
            }

            await _waitIfPaused(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            await _controller.UnloadAsync(material, _stations[^1], cancellationToken);
            _positions[^1].Release();
        }

        private async Task TransferAsync(LineMaterial material, int index, CancellationToken cancellationToken)
        {
            var target = _stations[index + 1];
            await _positions[index + 1].WaitAsync(cancellationToken);
            await WaitCanReceiveAsync(target, cancellationToken);

            var source = _positions[index];
            var cleared = 0;
            await _controller.TransferAsync(material, _stations[index], target, () =>
            {
                // 设备确认搬出后即可释放源工位，目标工位继续等到位。
                if (Interlocked.Exchange(ref cleared, 1) == 0) source.Release();
            }, cancellationToken);
            if (Volatile.Read(ref cleared) == 0)
                throw new InvalidOperationException("转料到位后未收到源工位腾空确认。");
        }

        private async Task WaitCanReceiveAsync(Guid stationId, CancellationToken cancellationToken)
        {
            await _waitIfPaused(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            await _controller.WaitCanReceiveAsync(stationId, cancellationToken);
            await _waitIfPaused(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
