using System.Security.Claims;
using SnapPick.Common.Entities;
using SnapPick.Common.Interfaces;

namespace SnapPick.API.Auth;

public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public int? Id => int.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    public string? Role => Principal?.FindFirstValue(ClaimTypes.Role);
    public string? Name => Principal?.Identity?.Name;
    public bool IsAdmin => Role == Roles.Admin;
    public bool IsManagement => Role is Roles.Admin or Roles.OperationsManager;

    // Shortcut for controllers: the id of the logged-in user, or an exception if there isn't one.
    public static int RequireId(ICurrentUser user) =>
        user.Id ?? throw new UnauthorizedAccessException("Not logged in.");
}
