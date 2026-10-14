using BarChip.PermissionControl.Models;

namespace BarChip.PermissionControl.Abstractions;

public interface IPermissionAuthenticationService
{
   AuthenticationResult Authenticate(string userName, string password);
}
