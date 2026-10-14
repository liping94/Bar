using FlowEngine;

namespace FlowEngine.Tests;

internal static class Program
{
    private static readonly TimeSpan TestTimeout =
        TimeSpan.FromSeconds(5);

    private static async Task<int> Main()
    {
        var tests = new (string Name, Func<Task> Execute)[]
        {
            ("多物料并发执行与数据隔离", TestConcurrentMaterialsAsync),
            ("第二工位 FIFO 放行且不等待前序完成", TestSecondStationGateAsync),
            ("第一和第三工位按名称复用闸门", TestGateCanTargetFirstOrThirdStationAsync),
            ("目标工位前失败不会造成调度死锁", TestGateStopsAfterPreGateFailureAsync),
            ("调度取消不会启动等待物料", TestSchedulerCancellationAsync),
            ("暂停与继续", TestPauseAndResumeAsync),
            ("Control.Stop 停止流程", TestControlStopAsync),
            ("外部 CancellationToken 取消", TestExternalCancellationAsync),
            ("单个物料失败隔离", TestFailureIsolationAsync),
            ("ProcessRunner 重复执行保护", TestRunnerCanOnlyRunOnceAsync)
        };

        var passed = 0;
        var failed = 0;

        Console.WriteLine("FlowEngine 多线程与流程控制测试");
        Console.WriteLine(new string('-', 48));

        foreach (var test in tests)
        {
            try
            {
                await test.Execute().ConfigureAwait(false);
                passed++;
                Console.WriteLine($"[PASS] {test.Name}");
            }
            catch (Exception exception)
            {
                failed++;
                Console.WriteLine($"[FAIL] {test.Name}");
                Console.WriteLine($"       {exception.Message}");
            }
        }

        Console.WriteLine(new string('-', 48));
        Console.WriteLine($"通过: {passed}，失败: {failed}，总计: {tests.Length}");

        return failed == 0 ? 0 : 1;
    }

    private static async Task TestConcurrentMaterialsAsync()
    {
        const int maxDeviceConcurrency = 2;
        var tester = new FakeTester(
            maxDeviceConcurrency,
            TimeSpan.FromMilliseconds(80));
        var process = BuildStandardProcess(tester);
        var materialIds = new[]
        {
            "M-001",
            "M-002",
            "M-003",
            "M-004",
            "M-005",
            "M-006"
        };

        var results = await Task.WhenAll(
            materialIds.Select(materialId =>
                RunMaterialAsync(process, materialId)))
            .ConfigureAwait(false);

        AssertEqual(
            materialIds.Length,
            results.Length,
            "批量执行结果数量不正确。");
        Assert(
            results.All(result =>
                result.State == FlowExecutionState.Completed),
            "所有物料都应该执行完成。");
        Assert(
            results.All(result => result.Data.Loaded),
            "所有物料都应该完成上料 Action。");
        Assert(
            results.All(result => result.Data.SoaPassed),
            "所有物料都应该完成 SOA Action。");
        Assert(
            results.All(result => result.Data.ResultSaved),
            "所有物料都应该完成保存 Action。");

        var resultByMaterial = results.ToDictionary(
            result => result.Data.MaterialId);

        foreach (var materialId in materialIds)
        {
            var result = resultByMaterial[materialId];

            AssertEqual(
                materialId,
                result.Data.MaterialId,
                "流程结果中的物料编号发生串线。");
            AssertEqual(
                $"LIV:{materialId}:CH:2",
                result.Data.LivResult,
                "LIV 结果没有对应到当前物料。");
        }

        AssertEqual(
            materialIds.Length,
            tester.CallCount,
            "模拟设备调用次数不正确。");
        Assert(
            tester.MaxObservedConcurrency <= maxDeviceConcurrency,
            "设备并发数超过了配置上限。");
        Assert(
            tester.MaxObservedConcurrency >= 2,
            "测试没有观察到多个物料同时调用设备。");
    }

    private static async Task TestSecondStationGateAsync()
    {
        var entryBus = new StationEntrySignalBus();
        var holdStarted = NewCompletionSource<bool>();
        var holdRelease = NewCompletionSource<bool>();
        var process = BuildGatedProcess(
            entryBus,
            holdMaterialId: "M-001",
            holdStarted: holdStarted,
            holdRelease: holdRelease);
        var materialIds = new[]
        {
            "M-001",
            "M-002",
            "M-003",
            "M-004"
        };
        var scheduler = new FifoMaterialScheduler(
            process,
            materialIds,
            "电气测试工位",
            entryBus);

        var schedulerTask = scheduler.RunAsync();

        await WaitWithTimeout(
            holdStarted.Task,
            "M-001 没有进入第二工位后的阻塞检查点。")
            .ConfigureAwait(false);
        await WaitWithTimeout(
            scheduler.WaitForMaterialStartedAsync("M-002"),
            "M-001 到达第二工位后没有放行 M-002。")
            .ConfigureAwait(false);

        Assert(
            !scheduler.Events.Contains("Completed:M-001"),
            "M-002 启动前不应该要求 M-001 完成整条流程。");

        holdRelease.TrySetResult(true);

        var results = await WaitWithTimeout(
            schedulerTask,
            "第二工位 FIFO 调度没有完成。").ConfigureAwait(false);

        AssertEqual(
            materialIds.Length,
            results.Count,
            "第二工位调度结果数量不正确。");
        Assert(
            results.All(result =>
                result.State == FlowExecutionState.Completed),
            "第二工位调度中的所有物料都应该完成。");
        Assert(
            results.All(result =>
                result.Data.ElectricalStationMaterialId == result.Data.MaterialId),
            "电气工位业务数据发生交叉污染。");
        AssertStartAndEntryOrder(
            scheduler.Events,
            materialIds,
            "第二工位 FIFO 顺序错误。");
    }

    private static async Task TestGateCanTargetFirstOrThirdStationAsync()
    {
        var materialIds = new[]
        {
            "M-001",
            "M-002",
            "M-003"
        };

        foreach (var targetStationName in new[]
        {
            "上料工位",
            "下料工位"
        })
        {
            var entryBus = new StationEntrySignalBus();
            var process = BuildGatedProcess(entryBus);
            var scheduler = new FifoMaterialScheduler(
                process,
                materialIds,
                targetStationName,
                entryBus);

            var results = await WaitWithTimeout(
                scheduler.RunAsync(),
                $"{targetStationName} 闸门调度没有完成。")
                .ConfigureAwait(false);

            AssertEqual(
                materialIds.Length,
                results.Count,
                $"{targetStationName} 调度结果数量不正确。");
            Assert(
                results.All(result =>
                    result.State == FlowExecutionState.Completed),
                $"{targetStationName} 闸门中的所有物料都应该完成。");
            AssertStartAndEntryOrder(
                scheduler.Events,
                materialIds,
                $"{targetStationName} 没有按 FIFO 顺序放行。");
        }
    }

    private static async Task TestGateStopsAfterPreGateFailureAsync()
    {
        var entryBus = new StationEntrySignalBus();
        var process = BuildGatedProcess(
            entryBus,
            failedMaterialId: "M-001");
        var materialIds = new[]
        {
            "M-001",
            "M-002",
            "M-003"
        };
        var scheduler = new FifoMaterialScheduler(
            process,
            materialIds,
            "电气测试工位",
            entryBus);

        var results = await WaitWithTimeout(
            scheduler.RunAsync(),
            "目标工位前失败后调度器没有返回。").ConfigureAwait(false);

        AssertEqual(
            1,
            results.Count,
            "目标工位前失败后不应该启动后续物料。");
        AssertEqual(
            FlowExecutionState.Failed,
            results[0].State,
            "目标工位前失败的物料应该返回 Failed。");
        AssertEqual(
            1,
            scheduler.CreatedRunnerCount,
            "目标工位前失败后创建了多余 Runner。");
        Assert(
            scheduler.Events.Contains("Start:M-001"),
            "失败物料没有启动记录。");
        Assert(
            !scheduler.Events.Contains("EnterStation:M-001"),
            "目标工位前失败的物料不应该产生到站信号。");
        Assert(
            !scheduler.Events.Contains("Start:M-002"),
            "前序物料失败后不应该启动 M-002。");
    }

    private static async Task TestSchedulerCancellationAsync()
    {
        var entryBus = new StationEntrySignalBus();
        var blockingStarted = NewCompletionSource<bool>();
        var process = BuildGatedProcess(
            entryBus,
            blockingMaterialId: "M-001",
            blockingStarted: blockingStarted);
        var materialIds = new[]
        {
            "M-001",
            "M-002",
            "M-003"
        };
        var scheduler = new FifoMaterialScheduler(
            process,
            materialIds,
            "电气测试工位",
            entryBus);
        using var cancellationSource = new CancellationTokenSource();

        var schedulerTask = scheduler.RunAsync(
            cancellationSource.Token);

        await WaitWithTimeout(
            blockingStarted.Task,
            "调度取消测试中的前置 Action 没有启动。")
            .ConfigureAwait(false);

        cancellationSource.Cancel();

        var results = await WaitWithTimeout(
            schedulerTask,
            "调度取消后没有及时返回。").ConfigureAwait(false);

        AssertEqual(
            1,
            results.Count,
            "调度取消后不应该启动等待中的物料。");
        AssertEqual(
            FlowExecutionState.Cancelled,
            results[0].State,
            "已启动物料应该收到调度取消并返回 Cancelled。");
        AssertEqual(
            1,
            scheduler.CreatedRunnerCount,
            "调度取消后创建了多余 Runner。");
        Assert(
            !scheduler.Events.Contains("Start:M-002"),
            "调度取消后不应该启动 M-002。");
    }

    private static async Task TestPauseAndResumeAsync()
    {
        var pauseAction = new PauseBoundaryAction();
        var nextAction = new CountingAction();
        var process = new ProcessDefinition("暂停继续测试")
            .Add(
                new StationDefinition("暂停工位")
                    .Add(pauseAction)
                    .Add(nextAction));
        var runner = new ProcessRunner<MaterialProcessData>(process);
        var runTask = runner.RunAsync(
            new MaterialProcessData { MaterialId = "PAUSE-001" });

        await WaitWithTimeout(
            pauseAction.Started,
            "暂停 Action 未开始执行。").ConfigureAwait(false);

        runner.Control.Pause();

        await WaitForStateAsync(
            runner.Control,
            FlowExecutionState.Paused).ConfigureAwait(false);

        pauseAction.Release();

        Assert(
            !pauseAction.PassedPauseBoundary.IsCompleted,
            "流程暂停后不应该越过暂停检查点。");
        Assert(
            !nextAction.Executed,
            "流程暂停期间不应该执行后续 Action。");

        runner.Control.Resume();

        var result = await WaitWithTimeout(
            runTask,
            "暂停后的流程没有恢复完成。").ConfigureAwait(false);

        AssertEqual(
            FlowExecutionState.Completed,
            result.State,
            "恢复后的流程状态不正确。");
        Assert(
            pauseAction.PassedPauseBoundary.IsCompleted,
            "恢复后暂停 Action 没有继续执行。");
        Assert(
            nextAction.Executed,
            "恢复后后续 Action 没有执行。");
    }

    private static async Task TestControlStopAsync()
    {
        var blockingAction = new CancellationAwareBlockingAction();
        var nextAction = new CountingAction();
        var process = new ProcessDefinition("停止测试")
            .Add(
                new StationDefinition("停止工位")
                    .Add(blockingAction)
                    .Add(nextAction));
        var runner = new ProcessRunner<MaterialProcessData>(process);
        var runTask = runner.RunAsync(
            new MaterialProcessData { MaterialId = "STOP-001" });

        await WaitWithTimeout(
            blockingAction.Started,
            "可取消 Action 未开始执行。").ConfigureAwait(false);

        runner.Control.Stop();

        await WaitWithTimeout(
            blockingAction.CancellationObserved,
            "Control.Stop 没有传递到当前 Action。").ConfigureAwait(false);

        var result = await WaitWithTimeout(
            runTask,
            "停止后的流程没有返回结果。").ConfigureAwait(false);

        AssertEqual(
            FlowExecutionState.Cancelled,
            result.State,
            "Control.Stop 后流程应该是 Cancelled。");
        Assert(
            !nextAction.Executed,
            "当前 Action 被停止后不应该执行后续 Action。");
    }

    private static async Task TestExternalCancellationAsync()
    {
        var tester = new CancellationAwareTester();
        var process = new ProcessDefinition("外部取消测试")
            .WithCommonSettings(new CommonSettings
            {
                DeviceCode = "CANCEL-DEVICE"
            })
            .Add(
                new StationDefinition("LIV 工位")
                    .WithSettings(new StationSettings { Channel = 2 })
                    .Add(new LivTestAction(tester)));
        var runner = new ProcessRunner<MaterialProcessData>(process);
        using var cancellationSource = new CancellationTokenSource();
        var runTask = runner.RunAsync(
            new MaterialProcessData { MaterialId = "CANCEL-001" },
            cancellationSource.Token);

        await WaitWithTimeout(
            tester.Started,
            "模拟设备没有开始执行。").ConfigureAwait(false);

        cancellationSource.Cancel();

        await WaitWithTimeout(
            tester.CancellationObserved,
            "外部 CancellationToken 没有传递到设备调用。")
            .ConfigureAwait(false);

        var result = await WaitWithTimeout(
            runTask,
            "外部取消后的流程没有返回结果。").ConfigureAwait(false);

        AssertEqual(
            FlowExecutionState.Cancelled,
            result.State,
            "外部取消后流程应该是 Cancelled。");
    }

    private static async Task TestFailureIsolationAsync()
    {
        const string failedMaterialId = "FAIL-003";
        var process = new ProcessDefinition("失败隔离测试")
            .Add(
                new StationDefinition("业务工位")
                    .Add(new FailForMaterialAction(failedMaterialId))
                    .Add(new CompletionAction()));
        var materialIds = new[]
        {
            "FAIL-001",
            "FAIL-002",
            failedMaterialId,
            "FAIL-004"
        };

        var results = await Task.WhenAll(
            materialIds.Select(materialId =>
                RunMaterialAsync(process, materialId)))
            .ConfigureAwait(false);

        var failedResult = results.Single(
            result => result.Data.MaterialId == failedMaterialId);
        var successfulResults = results.Where(
            result => result.Data.MaterialId != failedMaterialId);

        AssertEqual(
            FlowExecutionState.Failed,
            failedResult.State,
            "指定物料应该进入 Failed 状态。");
        Assert(
            failedResult.Error is FlowActionExecutionException,
            "失败结果应该包含 FlowActionExecutionException。");
        Assert(
            failedResult.Error?.InnerException is InvalidOperationException,
            "失败结果应该保留 Action 的原始异常。");
        Assert(
            !failedResult.Data.CompletionActionReached,
            "失败物料不应该执行失败 Action 后面的步骤。");
        Assert(
            successfulResults.All(result =>
                result.State == FlowExecutionState.Completed
                && result.Data.CompletionActionReached),
            "其他物料不应该受到单个失败物料的影响。");
    }

    private static async Task TestRunnerCanOnlyRunOnceAsync()
    {
        var process = new ProcessDefinition("Runner 一次性测试")
            .Add(
                new StationDefinition("普通工位")
                    .Add(new CompletionAction()));
        var runner = new ProcessRunner<MaterialProcessData>(process);
        var data = new MaterialProcessData { MaterialId = "ONCE-001" };

        var firstResult = await runner.RunAsync(data).ConfigureAwait(false);

        AssertEqual(
            FlowExecutionState.Completed,
            firstResult.State,
            "Runner 第一次执行应该成功。");

        await AssertThrowsAsync<InvalidOperationException>(
            () => runner.RunAsync(data),
            "同一个 ProcessRunner 第二次执行应该抛出异常。")
            .ConfigureAwait(false);
    }

    private static ProcessDefinition BuildGatedProcess(
        StationEntrySignalBus entryBus,
        string? failedMaterialId = null,
        string? blockingMaterialId = null,
        TaskCompletionSource<bool>? blockingStarted = null,
        string? holdMaterialId = null,
        TaskCompletionSource<bool>? holdStarted = null,
        TaskCompletionSource<bool>? holdRelease = null)
    {
        var loadingStation = new StationDefinition("上料工位")
            .Add(new StationEntrySignalAction(entryBus, "上料工位"));

        if (blockingMaterialId is not null)
        {
            loadingStation.Add(
                new CancellationAwareBlockingAction(
                    blockingMaterialId,
                    blockingStarted
                        ?? throw new ArgumentNullException(
                            nameof(blockingStarted))));
        }

        if (failedMaterialId is not null)
        {
            loadingStation.Add(
                new FailForMaterialAction(failedMaterialId));
        }

        loadingStation.Add(new LoadMaterialAction());

        var electricalStation = new StationDefinition("电气测试工位")
            .Add(new StationEntrySignalAction(entryBus, "电气测试工位"));

        if (holdMaterialId is not null)
        {
            electricalStation.Add(
                new HoldAfterEntryAction(
                    holdMaterialId,
                    holdStarted
                        ?? throw new ArgumentNullException(
                            nameof(holdStarted)),
                    holdRelease
                        ?? throw new ArgumentNullException(
                            nameof(holdRelease))));
        }

        electricalStation.Add(new MarkElectricalAction());

        return new ProcessDefinition("工位 FIFO 闸门测试流程")
            .Add(loadingStation)
            .Add(electricalStation)
            .Add(
                new StationDefinition("下料工位")
                    .Add(new StationEntrySignalAction(entryBus, "下料工位"))
                    .Add(new SaveResultAction()));
    }

    private static ProcessDefinition BuildStandardProcess(FakeTester tester)
    {
        return new ProcessDefinition("批量物料测试流程")
            .WithCommonSettings(new CommonSettings
            {
                DeviceCode = "FAKE-TESTER-01"
            })
            .Add(
                new StationDefinition("上料工位")
                    .WithSettings(new StationSettings { Channel = 1 })
                    .Add(new LoadMaterialAction()))
            .Add(
                new StationDefinition("电气测试工位")
                    .WithSettings(new StationSettings { Channel = 2 })
                    .Add(new LivTestAction(tester))
                    .Add(new SoaTestAction()))
            .Add(
                new StationDefinition("下料工位")
                    .WithSettings(new StationSettings { Channel = 3 })
                    .Add(new SaveResultAction()));
    }

    private static async Task<ProcessExecutionResult<MaterialProcessData>>
        RunMaterialAsync(
            ProcessDefinition process,
            string materialId)
    {
        var runner = new ProcessRunner<MaterialProcessData>(process);
        var data = new MaterialProcessData
        {
            MaterialId = materialId
        };

        return await runner.RunAsync(data).ConfigureAwait(false);
    }

    private static void AssertStartAndEntryOrder(
        IReadOnlyCollection<string> events,
        IReadOnlyList<string> materialIds,
        string message)
    {
        var gateEvents = events
            .Where(item =>
                item.StartsWith("Start:", StringComparison.Ordinal)
                || item.StartsWith(
                    "EnterStation:",
                    StringComparison.Ordinal))
            .ToArray();
        var expectedEvents = materialIds
            .SelectMany(materialId => new[]
            {
                $"Start:{materialId}",
                $"EnterStation:{materialId}"
            })
            .ToArray();

        Assert(
            gateEvents.SequenceEqual(expectedEvents),
            $"{message} 期望: {string.Join(", ", expectedEvents)}，" +
            $"实际: {string.Join(", ", gateEvents)}。");
    }

    private static async Task WaitForStateAsync(
        ProcessExecutionControl control,
        FlowExecutionState expectedState)
    {
        if (control.State == expectedState)
        {
            return;
        }

        var stateReached = NewCompletionSource<bool>();
        EventHandler<FlowExecutionState>? handler = null;
        handler = (_, state) =>
        {
            if (state == expectedState)
            {
                stateReached.TrySetResult(true);
            }
        };

        control.StateChanged += handler;

        try
        {
            if (control.State != expectedState)
            {
                await WaitWithTimeout(
                    stateReached.Task,
                    $"流程没有进入预期状态 {expectedState}。")
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            control.StateChanged -= handler;
        }
    }

    private static async Task WaitWithTimeout(
        Task task,
        string timeoutMessage)
    {
        var timeoutTask = Task.Delay(TestTimeout);
        var completedTask = await Task.WhenAny(task, timeoutTask)
            .ConfigureAwait(false);

        if (completedTask != task)
        {
            throw new TestFailureException(timeoutMessage);
        }

        await task.ConfigureAwait(false);
    }

    private static async Task<T> WaitWithTimeout<T>(
        Task<T> task,
        string timeoutMessage)
    {
        var timeoutTask = Task.Delay(TestTimeout);
        var completedTask = await Task.WhenAny(task, timeoutTask)
            .ConfigureAwait(false);

        if (completedTask != task)
        {
            throw new TestFailureException(timeoutMessage);
        }

        return await task.ConfigureAwait(false);
    }

    private static async Task AssertThrowsAsync<TException>(
        Func<Task> action,
        string failureMessage)
        where TException : Exception
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (TException)
        {
            return;
        }

        throw new TestFailureException(failureMessage);
    }

    private static TaskCompletionSource<T> NewCompletionSource<T>()
    {
        return new TaskCompletionSource<T>(
            TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new TestFailureException(message);
        }
    }

    private static void AssertEqual<T>(
        T expected,
        T actual,
        string message)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new TestFailureException(
                $"{message} 期望值: {expected}，实际值: {actual}。");
        }
    }

    private sealed class FifoMaterialScheduler
    {
        private readonly object _syncRoot = new();
        private readonly ProcessDefinition _process;
        private readonly IReadOnlyList<string> _materialIds;
        private readonly string _targetStationName;
        private readonly StationEntrySignalBus _entryBus;
        private readonly Dictionary<string, TaskCompletionSource<bool>>
            _entrySignals;
        private readonly Dictionary<string, TaskCompletionSource<bool>>
            _startSignals;
        private readonly List<string> _events = new();
        private int _createdRunnerCount;

        public FifoMaterialScheduler(
            ProcessDefinition process,
            IReadOnlyList<string> materialIds,
            string targetStationName,
            StationEntrySignalBus entryBus)
        {
            _process = process
                ?? throw new ArgumentNullException(nameof(process));
            _materialIds = materialIds?.ToArray()
                ?? throw new ArgumentNullException(nameof(materialIds));
            _targetStationName = string.IsNullOrWhiteSpace(targetStationName)
                ? throw new ArgumentException(
                    "目标工位名称不能为空。",
                    nameof(targetStationName))
                : targetStationName;
            _entryBus = entryBus
                ?? throw new ArgumentNullException(nameof(entryBus));
            _entrySignals = _materialIds.ToDictionary(
                materialId => materialId,
                _ => NewCompletionSource<bool>());
            _startSignals = _materialIds.ToDictionary(
                materialId => materialId,
                _ => NewCompletionSource<bool>());
        }

        public IReadOnlyCollection<string> Events
        {
            get
            {
                lock (_syncRoot)
                {
                    return _events.ToArray();
                }
            }
        }

        public int CreatedRunnerCount =>
            Volatile.Read(ref _createdRunnerCount);

        public Task WaitForMaterialStartedAsync(string materialId)
        {
            if (!_startSignals.TryGetValue(materialId, out var signal))
            {
                throw new ArgumentException(
                    $"未知物料 {materialId}。",
                    nameof(materialId));
            }

            return signal.Task;
        }

        public async Task<IReadOnlyList<ProcessExecutionResult<MaterialProcessData>>>
            RunAsync(CancellationToken cancellationToken = default)
        {
            ValidateTargetStation();

            var runnerTasks =
                new List<Task<ProcessExecutionResult<MaterialProcessData>>>();
            using var subscription = _entryBus.Subscribe(HandleStationEntry);

            for (var index = 0; index < _materialIds.Count; index++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var materialId = _materialIds[index];
                var runnerTask = StartMaterial(
                    materialId,
                    cancellationToken);
                runnerTasks.Add(runnerTask);

                if (index == _materialIds.Count - 1)
                {
                    break;
                }

                var shouldContinue = await WaitUntilNextMaterialCanStartAsync(
                    materialId,
                    runnerTask,
                    cancellationToken).ConfigureAwait(false);

                if (!shouldContinue)
                {
                    break;
                }
            }

            var results =
                new List<ProcessExecutionResult<MaterialProcessData>>();

            foreach (var runnerTask in runnerTasks)
            {
                var result = await runnerTask.ConfigureAwait(false);
                results.Add(result);
                RecordEvent($"Completed:{result.Data.MaterialId}");
            }

            return results;
        }

        private Task<ProcessExecutionResult<MaterialProcessData>> StartMaterial(
            string materialId,
            CancellationToken cancellationToken)
        {
            var data = new MaterialProcessData
            {
                MaterialId = materialId
            };
            var runner = new ProcessRunner<MaterialProcessData>(_process);

            Interlocked.Increment(ref _createdRunnerCount);
            RecordEvent($"Start:{materialId}");
            _startSignals[materialId].TrySetResult(true);

            return runner.RunAsync(data, cancellationToken);
        }

        private async Task<bool> WaitUntilNextMaterialCanStartAsync(
            string materialId,
            Task<ProcessExecutionResult<MaterialProcessData>> runnerTask,
            CancellationToken cancellationToken)
        {
            var entryTask = _entrySignals[materialId].Task;
            var cancellationTask = cancellationToken.CanBeCanceled
                ? Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken)
                : Task.Delay(Timeout.InfiniteTimeSpan);

            var completedTask = await Task.WhenAny(
                entryTask,
                runnerTask,
                cancellationTask).ConfigureAwait(false);

            if (entryTask.IsCompleted)
            {
                return true;
            }

            if (completedTask == cancellationTask)
            {
                return false;
            }

            var result = await runnerTask.ConfigureAwait(false);

            return _entrySignals[materialId].Task.IsCompleted
                && result.State != FlowExecutionState.Cancelled;
        }

        private void HandleStationEntry(StationEntrySignal signal)
        {
            if (!string.Equals(
                    signal.StationName,
                    _targetStationName,
                    StringComparison.Ordinal))
            {
                return;
            }

            if (!_entrySignals.TryGetValue(
                    signal.MaterialId,
                    out var entrySignal))
            {
                return;
            }

            RecordEvent($"EnterStation:{signal.MaterialId}");
            entrySignal.TrySetResult(true);
        }

        private void ValidateTargetStation()
        {
            if (!_process.Stations.Any(station =>
                    string.Equals(
                        station.Name,
                        _targetStationName,
                        StringComparison.Ordinal)))
            {
                throw new InvalidOperationException(
                    $"流程中不存在目标工位 {_targetStationName}。");
            }
        }

        private void RecordEvent(string value)
        {
            lock (_syncRoot)
            {
                _events.Add(value);
            }
        }
    }

    private sealed class StationEntrySignalBus
    {
        private readonly object _syncRoot = new();
        private readonly List<Action<StationEntrySignal>> _handlers = new();

        public IDisposable Subscribe(Action<StationEntrySignal> handler)
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            lock (_syncRoot)
            {
                _handlers.Add(handler);
            }

            return new Subscription(this, handler);
        }

        public void ReportEntry(string stationName, string materialId)
        {
            Action<StationEntrySignal>[] handlers;

            lock (_syncRoot)
            {
                handlers = _handlers.ToArray();
            }

            var signal = new StationEntrySignal(stationName, materialId);

            foreach (var handler in handlers)
            {
                handler(signal);
            }
        }

        private void Unsubscribe(Action<StationEntrySignal> handler)
        {
            lock (_syncRoot)
            {
                _handlers.Remove(handler);
            }
        }

        private sealed class Subscription : IDisposable
        {
            private readonly StationEntrySignalBus _bus;
            private Action<StationEntrySignal>? _handler;

            public Subscription(
                StationEntrySignalBus bus,
                Action<StationEntrySignal> handler)
            {
                _bus = bus;
                _handler = handler;
            }

            public void Dispose()
            {
                var handler = Interlocked.Exchange(ref _handler, null);

                if (handler is not null)
                {
                    _bus.Unsubscribe(handler);
                }
            }
        }
    }

    private readonly record struct StationEntrySignal(
        string StationName,
        string MaterialId);

    private sealed class MaterialProcessData
    {
        public string MaterialId { get; init; } = string.Empty;

        public bool Loaded { get; set; }

        public string? LivResult { get; set; }

        public bool SoaPassed { get; set; }

        public bool ResultSaved { get; set; }

        public bool CompletionActionReached { get; set; }

        public string? ElectricalStationMaterialId { get; set; }
    }

    private sealed class CommonSettings
    {
        public string DeviceCode { get; init; } = string.Empty;
    }

    private sealed class StationSettings
    {
        public int Channel { get; init; }
    }

    private sealed class StationEntrySignalAction
        : FlowAction<MaterialProcessData>
    {
        private readonly StationEntrySignalBus _entryBus;
        private readonly string _stationName;

        public StationEntrySignalAction(
            StationEntrySignalBus entryBus,
            string stationName)
        {
            _entryBus = entryBus;
            _stationName = stationName;
        }

        public override string Name => $"进入{_stationName}";

        protected override Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _entryBus.ReportEntry(_stationName, context.Data.MaterialId);
            return Task.CompletedTask;
        }
    }

    private sealed class HoldAfterEntryAction
        : FlowAction<MaterialProcessData>
    {
        private readonly string _materialId;
        private readonly TaskCompletionSource<bool> _started;
        private readonly TaskCompletionSource<bool> _release;

        public HoldAfterEntryAction(
            string materialId,
            TaskCompletionSource<bool> started,
            TaskCompletionSource<bool> release)
        {
            _materialId = materialId;
            _started = started;
            _release = release;
        }

        public override string Name => "到站后保持";

        protected override async Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            if (context.Data.MaterialId != _materialId)
            {
                return;
            }

            _started.TrySetResult(true);
            await _release.Task.WaitAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private sealed class MarkElectricalAction
        : FlowAction<MaterialProcessData>
    {
        public override string Name => "记录电气测试工位";

        protected override Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            context.Data.ElectricalStationMaterialId =
                context.Data.MaterialId;
            return Task.CompletedTask;
        }
    }

    private sealed class LoadMaterialAction : FlowAction<MaterialProcessData>
    {
        public override string Name => "上料";

        protected override Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            context.Data.Loaded = true;
            return Task.CompletedTask;
        }
    }

    private sealed class LivTestAction : FlowAction<MaterialProcessData>
    {
        private readonly ITestDevice _tester;

        public LivTestAction(ITestDevice tester)
        {
            _tester = tester;
        }

        public override string Name => "LIV 测试";

        protected override async Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            var common = context.GetCommonSettings<CommonSettings>();
            var station = context.GetStationSettings<StationSettings>();

            context.Data.LivResult = await _tester.TestAsync(
                common.DeviceCode,
                context.Data.MaterialId,
                station.Channel,
                cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed class SoaTestAction : FlowAction<MaterialProcessData>
    {
        public override string Name => "SOA 测试";

        protected override Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            if (!context.Data.Loaded
                || string.IsNullOrWhiteSpace(context.Data.LivResult))
            {
                throw new InvalidOperationException(
                    "SOA 测试缺少上料或 LIV 结果。");
            }

            context.Data.SoaPassed = true;
            return Task.CompletedTask;
        }
    }

    private sealed class SaveResultAction : FlowAction<MaterialProcessData>
    {
        public override string Name => "保存结果";

        protected override Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            context.Data.ResultSaved = true;
            return Task.CompletedTask;
        }
    }

    private sealed class CompletionAction : FlowAction<MaterialProcessData>
    {
        public override string Name => "完成标记";

        protected override Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            context.Data.CompletionActionReached = true;
            return Task.CompletedTask;
        }
    }

    private sealed class FailForMaterialAction : FlowAction<MaterialProcessData>
    {
        private readonly string _failedMaterialId;

        public FailForMaterialAction(string failedMaterialId)
        {
            _failedMaterialId = failedMaterialId;
        }

        public override string Name => "按物料模拟失败";

        protected override Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            if (context.Data.MaterialId == _failedMaterialId)
            {
                throw new InvalidOperationException(
                    $"模拟物料 {context.Data.MaterialId} 测试失败。");
            }

            return Task.CompletedTask;
        }
    }

    private sealed class PauseBoundaryAction : FlowAction<MaterialProcessData>
    {
        private readonly TaskCompletionSource<bool> _started =
            NewCompletionSource<bool>();
        private readonly TaskCompletionSource<bool> _release =
            NewCompletionSource<bool>();
        private readonly TaskCompletionSource<bool> _passedPauseBoundary =
            NewCompletionSource<bool>();

        public override string Name => "暂停检查点";

        public Task Started => _started.Task;

        public Task PassedPauseBoundary => _passedPauseBoundary.Task;

        public void Release()
        {
            _release.TrySetResult(true);
        }

        protected override async Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            _started.TrySetResult(true);
            await _release.Task.WaitAsync(cancellationToken)
                .ConfigureAwait(false);
            await context.WaitIfPausedAsync(cancellationToken)
                .ConfigureAwait(false);
            _passedPauseBoundary.TrySetResult(true);
        }
    }

    private sealed class CountingAction : FlowAction<MaterialProcessData>
    {
        private int _executed;

        public override string Name => "计数 Action";

        public bool Executed => Volatile.Read(ref _executed) != 0;

        protected override Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            Interlocked.Exchange(ref _executed, 1);
            return Task.CompletedTask;
        }
    }

    private sealed class CancellationAwareBlockingAction
        : FlowAction<MaterialProcessData>
    {
        private readonly string? _materialId;
        private readonly TaskCompletionSource<bool> _started =
            NewCompletionSource<bool>();
        private readonly TaskCompletionSource<bool> _cancellationObserved =
            NewCompletionSource<bool>();
        private readonly TaskCompletionSource<bool>? _externalStarted;

        public CancellationAwareBlockingAction()
        {
        }

        public CancellationAwareBlockingAction(
            string materialId,
            TaskCompletionSource<bool> started)
        {
            _materialId = materialId;
            _externalStarted = started;
        }

        public override string Name => "可取消阻塞 Action";

        public Task Started => _started.Task;

        public Task CancellationObserved => _cancellationObserved.Task;

        protected override async Task ExecuteAsync(
            ProcessContext<MaterialProcessData> context,
            CancellationToken cancellationToken)
        {
            if (_materialId is not null
                && context.Data.MaterialId != _materialId)
            {
                return;
            }

            _started.TrySetResult(true);
            _externalStarted?.TrySetResult(true);

            try
            {
                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                _cancellationObserved.TrySetResult(true);
                throw;
            }
        }
    }

    private interface ITestDevice
    {
        Task<string> TestAsync(
            string deviceCode,
            string materialId,
            int channel,
            CancellationToken cancellationToken);
    }

    private sealed class FakeTester : ITestDevice
    {
        private readonly SemaphoreSlim _deviceGate;
        private readonly TimeSpan _duration;
        private int _activeCalls;
        private int _maxObservedConcurrency;
        private int _callCount;

        public FakeTester(int maxConcurrency, TimeSpan duration)
        {
            _deviceGate = new SemaphoreSlim(maxConcurrency);
            _duration = duration;
        }

        public int CallCount => Volatile.Read(ref _callCount);

        public int MaxObservedConcurrency =>
            Volatile.Read(ref _maxObservedConcurrency);

        public async Task<string> TestAsync(
            string deviceCode,
            string materialId,
            int channel,
            CancellationToken cancellationToken)
        {
            await _deviceGate.WaitAsync(cancellationToken)
                .ConfigureAwait(false);

            var activeCalls = Interlocked.Increment(ref _activeCalls);
            UpdateMaximumConcurrency(activeCalls);
            Interlocked.Increment(ref _callCount);

            try
            {
                await Task.Delay(_duration, cancellationToken)
                    .ConfigureAwait(false);
                return $"LIV:{materialId}:CH:{channel}";
            }
            finally
            {
                Interlocked.Decrement(ref _activeCalls);
                _deviceGate.Release();
            }
        }

        private void UpdateMaximumConcurrency(int activeCalls)
        {
            while (true)
            {
                var currentMaximum =
                    Volatile.Read(ref _maxObservedConcurrency);

                if (activeCalls <= currentMaximum)
                {
                    return;
                }

                if (Interlocked.CompareExchange(
                        ref _maxObservedConcurrency,
                        activeCalls,
                        currentMaximum) == currentMaximum)
                {
                    return;
                }
            }
        }
    }

    private sealed class CancellationAwareTester : ITestDevice
    {
        private readonly TaskCompletionSource<bool> _started =
            NewCompletionSource<bool>();
        private readonly TaskCompletionSource<bool> _cancellationObserved =
            NewCompletionSource<bool>();

        public Task Started => _started.Task;

        public Task CancellationObserved => _cancellationObserved.Task;

        public async Task<string> TestAsync(
            string deviceCode,
            string materialId,
            int channel,
            CancellationToken cancellationToken)
        {
            _started.TrySetResult(true);

            try
            {
                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                _cancellationObserved.TrySetResult(true);
                throw;
            }

            return $"LIV:{materialId}:CH:{channel}";
        }
    }

    private sealed class TestFailureException : Exception
    {
        public TestFailureException(string message)
            : base(message)
        {
        }
    }
}
