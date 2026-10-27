using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl;

/// <summary>
/// 初始化 PermissionAuthenticationService 实例。
/// </summary>
/// <param name="store">持久化存储。</param>
public sealed class PermissionAuthenticationService(IPermissionStore store) : IPermissionAuthenticationService
{
   private readonly IPermissionStore _store = store ?? throw new ArgumentNullException(nameof(store));

   /// <summary>
   /// 验证用户名和密码并返回认证结果。
   /// </summary>
   /// <param name="userName">用户登录名。</param>
   /// <param name="password">密码。</param>
   /// <returns>包含用户或失败原因的认证结果。</returns>
   public AuthenticationResult Authenticate(string userName, string password)
   {
      if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
         return AuthenticationResult.Failed("LvInputPwd");

      var normalizedUserName = userName.Trim();
      var user = _store.GetUsers().FirstOrDefault(item =>
         PermissionKey.Comparer.Equals(item.UserName, normalizedUserName));

      if (user is null)
         return AuthenticationResult.Failed("LvNoAccount");
      if (user.IsEnabled == false)
         return AuthenticationResult.Failed("LvAccountUnUse");
      if (user.Credential is null)
         return AuthenticationResult.Failed("LvPwdNotSet");
      if (!user.Credential.Verify(password))
         return AuthenticationResult.Failed("LvPwdErr");

      return AuthenticationResult.Success(user);
   }
}
