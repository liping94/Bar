using BarChip.Core.Enums;
using BarChip.Core.Interfaces;
using BarChip.Core.Models;

namespace BarChip.Core;

public class WorkStation : IWorkStation, IDisposable
{
   public const int WorkStationCount = 2;

   private readonly object _syncRoot = new();
   private readonly List<IStationAction> _actions = new();
   private readonly SemaphoreSlim _runLock = new(1, 1);
   private CancellationTokenSource? _cts;
   private StationStatus _status = StationStatus.Idle;

   public WorkStation(StationMode mode, string prefix = "H")
      : this(mode, 1, prefix)
   {
   }

   public WorkStation(StationMode mode, int stationNo, string prefix = "H")
   {
      if (stationNo <= 0)
      {
         throw new ArgumentOutOfRangeException(nameof(stationNo), "工位编号必须从 1 开始。");
      }

      if (string.IsNullOrWhiteSpace(prefix))
      {
         throw new ArgumentException("工位标识不能为空。", nameof(prefix));
      }

      StationNo = stationNo;
      StationMode = mode;
      Prefix = prefix;
   }

   public int StationNo { get; }
   public StationMode StationMode { get; }
   public StationStatus Status
   {
      get
      {
         lock (_syncRoot)
         {
            return _status;
         }
      }
   }

   public string Prefix { get; }
   public StationContext? CurrentContext { get; private set; }
   public IReadOnlyList<IStationAction> Actions
   {
      get
      {
         lock (_syncRoot)
         {
            return _actions.ToList();
         }
      }
   }

   public event EventHandler<StationStatusChangedEventArgs>? StatusChanged;
   public event EventHandler<StationActionEventArgs>? ActionStarted;
   public event EventHandler<StationActionEventArgs>? ActionCompleted;

   public void AddAction(IStationAction action)
   {
      ArgumentNullException.ThrowIfNull(action);

      lock (_syncRoot)
      {
         if (IsBusy(_status))
         {
            throw new InvalidOperationException("工位运行过程中不能添加动作。");
         }

         _actions.Add(action);
      }
   }

   public async Task<StationRunResult> RunAsync(CancellationToken cancellationToken = default)
   {
      await _runLock.WaitAsync(cancellationToken).ConfigureAwait(false);

      StationContext? context = null;
      StationRunResult? runResult = null;
      CancellationTokenSource? linkedCts = null;

      try
      {
         ThrowIfDisabled();
         SetStatus(StationStatus.Initializing, "流程初始化。");

         var actions = GetActionSnapshot();
         context = new StationContext();
         runResult = new StationRunResult(StationMode, StationNo, Prefix, context);
         CurrentContext = context;

         linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
         lock (_syncRoot)
         {
            _cts = linkedCts;
         }

         if (actions.Count == 0)
         {
            const string message = "未配置动作，流程直接完成。";
            SetStatus(StationStatus.Finished, message);
            runResult.Complete(StationStatus.Finished, message);
            return runResult;
         }

         SetStatus(StationStatus.Running, "流程运行中。");

         for (var i = 0; i < actions.Count; i++)
         {
            linkedCts.Token.ThrowIfCancellationRequested();

            var action = actions[i];
            OnActionStarted(context, action, i);

            var startedAt = DateTimeOffset.Now;
            var result = await ExecuteActionAsync(action, context, linkedCts.Token).ConfigureAwait(false);
            var finishedAt = DateTimeOffset.Now;

            runResult.AddRecord(new ActionExecutionRecord
            {
               ActionName = action.Name,
               ActionIndex = i,
               IsSuccess = result.IsSuccess,
               Code = result.Code,
               Message = result.Message,
               StartedAt = startedAt,
               FinishedAt = finishedAt
            });

            OnActionCompleted(context, action, i, result);

            if (!result.IsSuccess)
            {
               var message = result.Message ?? $"{action.Name} 执行失败。";
               SetStatus(StationStatus.Error, message);
               runResult.Fail(StationStatus.Error, result.Code, message);
               return runResult;
            }

            if (result.StopFlow)
            {
               var message = result.Message ?? "流程主动停止。";
               SetStatus(StationStatus.Stopped, message);
               runResult.Complete(StationStatus.Stopped, message);
               return runResult;
            }
         }

         const string finishedMessage = "流程完成。";
         SetStatus(StationStatus.Finished, finishedMessage);
         runResult.Complete(StationStatus.Finished, finishedMessage);
         return runResult;
      }
      catch (OperationCanceledException)
      {
         context ??= new StationContext();
         runResult ??= new StationRunResult(StationMode, StationNo, Prefix, context);
         CurrentContext = context;

         const string message = "流程已取消。";
         SetStatus(StationStatus.Stopped, message);
         runResult.Fail(StationStatus.Stopped, "Canceled", message);
         return runResult;
      }
      catch (Exception ex)
      {
         context ??= new StationContext();
         runResult ??= new StationRunResult(StationMode, StationNo, Prefix, context);
         CurrentContext = context;

         SetStatus(StationStatus.Error, ex.Message);
         runResult.Fail(StationStatus.Error, "UnhandledException", ex.Message);
         return runResult;
      }
      finally
      {
         lock (_syncRoot)
         {
            _cts = null;
         }

         linkedCts?.Dispose();
         _runLock.Release();
      }
   }

   public void Cancel()
   {
      CancellationTokenSource? cts;

      lock (_syncRoot)
      {
         cts = _cts;
      }

      if (cts is null)
      {
         return;
      }

      SetStatus(StationStatus.Stopping, "流程停止中。");
      cts.Cancel();
   }

   public void Reset()
   {
      lock (_syncRoot)
      {
         if (IsBusy(_status))
         {
            throw new InvalidOperationException("工位运行过程中不能复位，请先停止流程。");
         }
      }

      SetStatus(StationStatus.Resetting, "工位复位中。");
      CurrentContext = null;
      SetStatus(StationStatus.Idle, "工位已复位。");
   }

   public void Dispose()
   {
      CancellationTokenSource? cts;

      lock (_syncRoot)
      {
         cts = _cts;
         _cts = null;
      }

      cts?.Cancel();
      cts?.Dispose();
      _runLock.Dispose();
   }

   private static bool IsBusy(StationStatus status)
   {
      return status is StationStatus.Initializing
         or StationStatus.Running
         or StationStatus.Stopping
         or StationStatus.Resetting;
   }

   private async Task<ActionResult> ExecuteActionAsync(
      IStationAction action,
      StationContext context,
      CancellationToken token)
   {
      try
      {
         return await action.ExecuteAsync(context, token).ConfigureAwait(false);
      }
      catch (OperationCanceledException) when (token.IsCancellationRequested)
      {
         throw;
      }
      catch (Exception ex)
      {
         return ActionResult.Fail($"{action.Name} 执行异常：{ex.Message}", exception: ex);
      }
   }

   private List<IStationAction> GetActionSnapshot()
   {
      lock (_syncRoot)
      {
         return _actions.ToList();
      }
   }

   private void ThrowIfDisabled()
   {
      if (Status == StationStatus.Disabled)
      {
         throw new InvalidOperationException("工位已禁用，不能启动流程。");
      }
   }

   private void SetStatus(StationStatus newStatus, string? message = null)
   {
      StationStatus oldStatus;

      lock (_syncRoot)
      {
         if (_status == newStatus)
         {
            return;
         }

         oldStatus = _status;
         _status = newStatus;
      }

      StatusChanged?.Invoke(this, new StationStatusChangedEventArgs
      {
         StationMode = StationMode,
         StationNo = StationNo,
         Prefix = Prefix,
         OldStatus = oldStatus,
         NewStatus = newStatus,
         Message = message
      });
   }

   private void OnActionStarted(StationContext context, IStationAction action, int actionIndex)
   {
      ActionStarted?.Invoke(this, new StationActionEventArgs
      {
         Context = context,
         StationNo = StationNo,
         Action = action,
         ActionIndex = actionIndex
      });
   }

   private void OnActionCompleted(
      StationContext context,
      IStationAction action,
      int actionIndex,
      ActionResult result)
   {
      ActionCompleted?.Invoke(this, new StationActionEventArgs
      {
         Context = context,
         StationNo = StationNo,
         Action = action,
         ActionIndex = actionIndex,
         Result = result
      });
   }
}


