using PermissionControl.Models;

namespace PermissionControl.Abstractions;

public interface IPermissionAuthenticationService
{
   AuthenticationResult Authenticate(string userName, string password);
}
