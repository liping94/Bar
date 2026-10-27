namespace BarChip.PermissionControl.Models;

/// <summary>
/// 用户认证结果及失败原因。
/// </summary>
/// <param name="IsAuthenticated">是否通过身份验证。</param>
/// <param name="User">用户信息。</param>
/// <param name="ErrorMessage">错误说明。</param>
public sealed record AuthenticationResult(
   bool IsAuthenticated,
   UserAccount? User,
   string? ErrorMessage)
{
   /// <summary>
   /// 创建成功的认证结果。
   /// </summary>
   /// <param name="user">用户信息。</param>
   /// <returns>包含用户或失败原因的认证结果。</returns>
   public static AuthenticationResult Success(UserAccount user) =>
      new(true, user, null);

   /// <summary>
   /// 创建失败的认证结果。
   /// </summary>
   /// <param name="errorMessage">错误说明。</param>
   /// <returns>包含用户或失败原因的认证结果。</returns>
   public static AuthenticationResult Failed(string errorMessage) =>
      new(false, null, errorMessage);
}
