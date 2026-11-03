namespace BarChip.View.Enums;

/// <summary>生产页显示的工位、Bar 和测试阶段状态。</summary>
public enum OperationState { Idle, Queued, Running, Paused, Stopping, Completed, Interrupted, Failed, EndedEarly }
