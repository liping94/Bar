using BarChip.Hardware.Abstractions;
using FlowEngine;

namespace BarChip.Flow.Actions;

public abstract class BaseAction : IFlowAction
{
   public abstract string Name { get; }
   public abstract Task ExecuteAsync(IProcessContext context, CancellationToken cancellationToken);

   [FlowParameter("是否启用", DefaultValue = true, Required = true)]
   public bool Enable { get; set; } = true;
}

