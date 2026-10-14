using BarChip.PermissionControl.Abstractions;
using BarChip.PermissionControl.Internal;
using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl;

public sealed class PermissionAuthenticationService(IPermissionStore store) : IPermissionAuthenticationService
{
   private readonly IPermissionStore _store = store ?? throw new ArgumentNullException(nameof(store));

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
