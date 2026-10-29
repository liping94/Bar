using System.ComponentModel;
using System.Windows;
using BarChip.PermissionControl.Abstractions;
using Prism.Mvvm;

namespace BarChip.PermissionControl;

/// <summary>
/// 提供当前账号的权限判定；缺少会话、用户或模块时拒绝访问。
/// </summary>
public sealed class PermissionSession : BindableBase
{
   /// <summary>
   /// 当前全局权限会话。
   /// </summary>
   public static PermissionSession Current { get; } = new();
   private IPermissionStore? _store;
   private PermissionService? _snapshot;
   public event EventHandler? Changed;
   /// <summary>
   /// 初始化 PermissionSession 实例。
   /// </summary>
   private PermissionSession() => AccountInfo.Instance.PropertyChanged += AccountChanged;
   public bool this[string code] => CanAccess(code);
   /// <summary>
   /// 是否已完成配置。
   /// </summary>
   public bool IsConfigured => _store is not null;
   /// <summary>
   /// 设置权限会话所需的账号和权限服务。
   /// </summary>
   /// <param name="store">持久化存储。</param>
   public void Configure(IPermissionStore store)
   {
      if (_store is not null) _store.DataChanged -= StoreChanged;
      _store = store;
      _snapshot = new PermissionService(store.LoadDataSet());
      store.DataChanged += StoreChanged;
      Notify();
   }
   /// <summary>
   /// 清除当前内容和选择状态。
   /// </summary>
   public void Clear()
   {
      if (_store is not null) _store.DataChanged -= StoreChanged;
      _store = null; _snapshot = null; Notify();
   }
   /// <summary>
   /// 判断当前用户是否具有指定模块权限。
   /// </summary>
   /// <param name="code">权限模块编码。</param>
   /// <returns>当前用户是否具有指定模块权限的判断结果。</returns>
   public bool CanAccess(string? code)
   {
      var id = AccountInfo.Instance.User?.Id;
      var snapshot = _snapshot;
      if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(code) || snapshot is null) return false;
      var pages = ApplicationPermissions.Leaves(code).ToArray();
      return pages.Length > 0
         ? pages.Any(p => p.Available && snapshot.HasPermission(id, p.Code))
         : snapshot.HasPermission(id, code);
   }
   /// <summary>
   /// 判断当前用户是否允许访问指定页面。
   /// </summary>
   /// <param name="view">页面名称。</param>
   /// <returns>当前用户是否允许访问指定页面的判断结果。</returns>
   public bool CanNavigate(string view) => ApplicationPermissions.ForView(view) is { } code && CanAccess(code);
   /// <summary>
   /// 检查当前用户是否具有指定权限，不满足时终止操作。
   /// </summary>
   /// <param name="code">权限模块编码。</param>
   public void Demand(string code)
   {
      if (!CanAccess(code)) throw new UnauthorizedAccessException(BarChip.Language.LangService.Instance.GetValue("UiYourAccountCannotAccessThisFeature"));
   }
   /// <summary>
   /// 在账号切换后更新权限会话。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void AccountChanged(object? sender, PropertyChangedEventArgs e)
   {
      if (e.PropertyName == nameof(AccountInfo.User)) Notify();
   }
   /// <summary>
   /// 在持久化数据变化后刷新关联状态。
   /// </summary>
   /// <param name="sender">触发事件的对象。</param>
   /// <param name="e">事件参数。</param>
   private void StoreChanged(object? sender, EventArgs e)
   {
      _snapshot = new PermissionService(_store!.LoadDataSet()); Notify();
   }
   /// <summary>
   /// 通知绑定目标刷新当前状态。
   /// </summary>
   private void Notify()
   {
      void Publish() { RaisePropertyChanged("Item[]"); Changed?.Invoke(this, EventArgs.Empty); }
      if (Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess()) dispatcher.Invoke(Publish);
      else Publish();
   }
}
