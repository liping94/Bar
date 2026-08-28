using BarChip.Core.Enums;
using BarChip.Core.Models;

namespace BarChip.Core.Interfaces;

public interface IWorkStation
{
   /// <summary>
   /// 工位编号，从 1 开始
   /// </summary>
   int StationNo { get; }

   /// <summary>
   /// 工位形式
   /// </summary>
   StationMode StationMode { get; }

   /// <summary>
   /// 工位状态
   /// </summary>
   StationStatus Status { get; }

   /// <summary>
   /// 工位标识 H：高温 N：常温等
   /// </summary>
   string Prefix { get; }

   StationContext? CurrentContext { get; }
   IReadOnlyList<IStationAction> Actions { get; }

   event EventHandler<StationStatusChangedEventArgs>? StatusChanged;
   event EventHandler<StationActionEventArgs>? ActionStarted;
   event EventHandler<StationActionEventArgs>? ActionCompleted;

   /// <summary>
   /// 添加流程行为
   /// </summary>
   /// <param name="action"></param>
   void AddAction(IStationAction action);

   /// <summary>
   /// 执行流程
   /// </summary>
   /// <returns></returns>
   Task<StationRunResult> RunAsync(CancellationToken cancellationToken = default);

   /// <summary>
   /// 取消流程
   /// </summary>
   void Cancel();

   /// <summary>
   /// 复位
   /// </summary>
   void Reset();
}


