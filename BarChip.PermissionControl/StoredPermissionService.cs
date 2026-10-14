using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl;

/// <summary>
/// 从 <see cref="IPermissionStore"/> 加载数据，并在配置提交后自动替换权限快照。
/// </summary>
/// <remarks>
/// 数据库读取只发生在初始化和配置变更时。普通权限判定始终转发给内存中的
/// <see cref="PermissionService"/>，不会让每次按钮点击都访问磁盘。
/// </remarks>
public sealed class StoredPermissionService : IPermissionService
{
   private readonly IPermissionStore _store;
   private readonly object _refreshLock = new();
   private PermissionService _current;
   private bool _isDisposed;

   /// <summary>
   /// 创建服务、加载初始数据库快照并订阅配置变化。
   /// </summary>
   public StoredPermissionService(IPermissionStore store)
   {
      _store = store ?? throw new ArgumentNullException(nameof(store));
      _current = new PermissionService(_store.LoadDataSet());
      _store.DataChanged += OnStoreDataChanged;
   }

   /// <inheritdoc />
   public AuthorizationResult Authorize(string userId, string moduleCode) =>
      Volatile.Read(ref _current).Authorize(userId, moduleCode);

   /// <inheritdoc />
   public bool HasPermission(string userId, string moduleCode) =>
      Volatile.Read(ref _current).HasPermission(userId, moduleCode);

   /// <inheritdoc />
   public IReadOnlyList<ModuleDefinition> GetAuthorizedModules(string userId) =>
      Volatile.Read(ref _current).GetAuthorizedModules(userId);

   /// <inheritdoc />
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

   private void OnStoreDataChanged(object? sender, EventArgs e) => Refresh();

   private void ThrowIfDisposed()
   {
      if (_isDisposed)
         throw new ObjectDisposedException(nameof(StoredPermissionService));
   }
}
