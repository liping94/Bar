namespace BarChip.PermissionControl.Models;

public sealed record AuthenticationResult(
   bool IsAuthenticated,
   UserAccount? User,
   string? ErrorMessage)
{
   public static AuthenticationResult Success(UserAccount user) =>
      new(true, user, null);

   public static AuthenticationResult Failed(string errorMessage) =>
      new(false, null, errorMessage);
}
