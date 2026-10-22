using BarChip.View.Profiles;
using Prism.Ioc;

namespace BarChip.View.Services;

public interface IOperationExecutionFactory
{
   Task<OperationExecutionService> GetAsync();
}

/// <summary>首页构造只取得工厂，开始测试时才加载流程模块。</summary>
public sealed class OperationExecutionFactory(OnDemandModuleLoader modules, IContainerProvider container) : IOperationExecutionFactory
{
   private Task<OperationExecutionService>? _creation;
   public Task<OperationExecutionService> GetAsync()
   {
      modules.Load(PrismModuleNames.FlowRuntimeModule);
      if (_creation is null || _creation.IsFaulted) _creation = Task.Run(() => container.Resolve<OperationExecutionService>());
      return _creation;
   }
}
