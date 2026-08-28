using BarChip.Core.Enums;

namespace BarChip.Core.Models;

public sealed class StationRunResult
{
   private readonly List<ActionExecutionRecord> _history = new();

   public StationRunResult(StationMode stationMode, string prefix, StationContext context)
      : this(stationMode, 1, prefix, context)
   {
   }

   public StationRunResult(StationMode stationMode, int stationNo, string prefix, StationContext context)
   {
      if (stationNo <= 0)
      {
         throw new ArgumentOutOfRangeException(nameof(stationNo), "工位编号必须从 1 开始。");
      }

      if (string.IsNullOrWhiteSpace(prefix))
      {
         throw new ArgumentException("工位标识不能为空。", nameof(prefix));
      }

      StationMode = stationMode;
      StationNo = stationNo;
      Prefix = prefix;
      Context = context ?? throw new ArgumentNullException(nameof(context));
   }

   public Guid RunId { get; } = Guid.NewGuid();
   public StationMode StationMode { get; }
   public int StationNo { get; }
   public string Prefix { get; }
   public StationContext Context { get; }
   public DateTimeOffset StartedAt { get; } = DateTimeOffset.Now;
   public DateTimeOffset? FinishedAt { get; private set; }
   public StationStatus FinalStatus { get; private set; } = StationStatus.Idle;
   public string? Message { get; private set; }
   public string? ErrorCode { get; private set; }
   public string? ErrorMessage { get; private set; }
   public IReadOnlyList<ActionExecutionRecord> History => _history;
   public bool HasError => !string.IsNullOrWhiteSpace(ErrorCode) || !string.IsNullOrWhiteSpace(ErrorMessage);
   public bool IsSuccess => !HasError && FinalStatus is StationStatus.Finished or StationStatus.Stopped;
   public TimeSpan? Duration => FinishedAt is null ? null : FinishedAt.Value - StartedAt;

   internal void AddRecord(ActionExecutionRecord record)
   {
      _history.Add(record);
   }

   internal void Complete(StationStatus finalStatus, string? message = null)
   {
      FinalStatus = finalStatus;
      Message = message;
      FinishedAt = DateTimeOffset.Now;
   }

   internal void Fail(StationStatus finalStatus, string? errorCode, string errorMessage)
   {
      FinalStatus = finalStatus;
      ErrorCode = errorCode;
      ErrorMessage = errorMessage;
      Message = errorMessage;
      FinishedAt = DateTimeOffset.Now;
   }
}

