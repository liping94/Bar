using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl;

/// <summary>
/// 从 <see cref="IPermissionStore" /> 加载数据，并在配置提交后自动替换权限快照。
/// </summary>
public sealed class StoredPermissionService : IPermissionService
{
   private readonly IPermissionStore _store;
   private readonly object _refreshLock = new();
   private PermissionService _current;
   private bool _isDisposed;

   /// <summary>
   /// 创建服务、加载初始数据库快照并订阅配置变化。
   /// </summary>
   /// <param name="store">持久化存储。</param>
   public StoredPermissionService(IPermissionStore store)
   {
      _store = store ?? throw new ArgumentNullException(nameof(store));
      _current = new PermissionService(_store.LoadDataSet());
      _store.DataChanged += OnStoreDataChanged;
   }

   /// <summary>
   /// 根据用户、角色及继承规则判定指定模块的访问权限。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <param name="moduleCode">权限模块编码。</param>
   /// <returns>包含允许状态和原因的权限判定结果。</returns>
   public AuthorizationResult Authorize(string userId, string moduleCode) =>
      Volatile.Read(ref _current).Authorize(userId, moduleCode);

   /// <summary>
   /// 判断是否具有权限。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <param name="moduleCode">权限模块编码。</param>
   /// <returns>具有权限的判断结果。</returns>
   public bool HasPermission(string userId, string moduleCode) =>
      Volatile.Read(ref _current).HasPermission(userId, moduleCode);

   /// <summary>
   /// 取得指定用户实际允许访问的模块集合。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <returns>权限模块定义集合。</returns>
   public IReadOnlyList<ModuleDefinition> GetAuthorizedModules(string userId) =>
      Volatile.Read(ref _current).GetAuthorizedModules(userId);

   /// <summary>
   /// 构造指定用户可见的模块树并补齐必要的祖先节点。
   /// </summary>
   /// <param name="userId">用户标识。</param>
   /// <returns>包含可访问节点及必要祖先的模块树。</returns>
   public IReadOnlyList<ModuleAccessNode> GetVisibleModuleTree(string userId) =>
      Volatile.Read(ref _current).GetVisibleModuleTree(userId);

   /// <summary>
   /// 主动从数据库重新加载；通常无需调用，仓储变更会自动触发。
   /// </summary>
   public void Refresh()
   {
      lock (_refreshLock)
      {
         ThrowIfDisposed();
         var replacement = new PermissionService(_store.LoadDataSet());
         Interlocked.Exchange(ref _current, replacement);
      }
   }

   /// <summary>
   /// 取消数据库变更订阅。仓储生命周期仍由创建它的调用方管理。
   /// </summary>
   public void Dispose()
   {
      lock (_refreshLock)
      {
         if (_isDisposed)
            return;

         _store.DataChanged -= OnStoreDataChanged;
         _isDisposed = true;
      }
   }

   /// <summary>
   /// 在持久化数据变化后更新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void OnStoreDataChanged(object? sender, EventArgs e) => Refresh();

   /// <summary>
   /// 检查实例是否已释放。
   /// </summary>
   private void ThrowIfDisposed()
   {
      if (_isDisposed)
         throw new ObjectDisposedException(nameof(StoredPermissionService));
   }
}
