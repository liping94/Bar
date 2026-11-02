using BarChip.Flow.Operation;
using BarChip.View.Profiles;
using Prism.Ioc;

namespace BarChip.View.Services.Operation;

public interface IOperationExecutionFactory
{
   /// <summary>
   /// 获取指定键对应的值。
   /// </summary>
   /// <returns>异步返回生产流程执行服务。</returns>
   Task<OperationExecutionService> GetAsync();
}

/// <summary>
/// 首页构造只取得工厂，开始测试时才加载流程模块。
/// </summary>
/// <param name="modules">模块集合。</param>
/// <param name="container">服务容器。</param>
public sealed class OperationExecutionFactory(OnDemandModuleLoader modules, IContainerProvider container) : IOperationExecutionFactory
{
   private Task<OperationExecutionService>? _creation;
   /// <summary>
   /// 获取指定键对应的值。
   /// </summary>
   /// <returns>异步返回生产流程执行服务。</returns>
   public Task<OperationExecutionService> GetAsync()
   {
      modules.Load(PrismModuleNames.FlowRuntimeModule);
      if (_creation is null || _creation.IsFaulted) _creation = Task.Run(container.Resolve<OperationExecutionService>);
      return _creation;
   }
}
