namespace FlowEngine;

/// <summary>节点选择的执行出口；异常仅由执行器捕获并路由。</summary>
public enum FlowOutput { Success, ConditionNotMet, Error }
