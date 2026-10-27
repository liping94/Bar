using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl.Abstractions;

public interface IPermissionAuthenticationService
{
   /// <summary>
   /// 验证用户名和密码并返回认证结果。
   /// </summary>
   /// <param name="userName">用户登录名。</param>
   /// <param name="password">密码。</param>
   /// <returns>包含用户或失败原因的认证结果。</returns>
   AuthenticationResult Authenticate(string userName, string password);
}
