using BarChip.PermissionControl.Models;
using Prism.Mvvm;

namespace BarChip.PermissionControl;

public class AccountInfo : BindableBase
{
   private static readonly Lazy<AccountInfo> Lazy = new(() => new AccountInfo());
   private UserAccount? _user;
   /// <summary>
   /// 共享实例。
   /// </summary>
   public static AccountInfo Instance => Lazy.Value;

   /// <summary>
   /// 用户信息。
   /// </summary>
   public UserAccount? User   
   {
      get => _user;
      set => SetProperty(ref _user, value);
   }
}