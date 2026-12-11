using System.Security.Claims;
using Eventa.Api.Data;
using Microsoft.AspNetCore.Identity;

namespace Eventa.Api.Auth;

public sealed record UserContext(
    AppUser User,
    bool IsAdmin,
    bool IsOrganizer,
    IReadOnlyList<string> Roles)
{
    public Guid Id => User.Id;
}

public sealed class CurrentUserService(
    IHttpContextAccessor httpContextAccessor,
    UserManager<AppUser> userManager)
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public Guid? Id
    {
        get
        {
            var value = Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public bool IsInRole(string role) => Principal?.IsInRole(role) == true;

    public async Task<UserContext?> GetAsync()
    {
        if (!IsAuthenticated || Principal is null)
        {
            return null;
        }

        var user = await userManager.GetUserAsync(Principal);
        if (user is null || user.Status == UserStatus.Blocked)
        {
            return null;
        }

        var roles = await userManager.GetRolesAsync(user);
        return new UserContext(
            user,
            roles.Contains(EventaRoles.DepartmentAdmin),
            roles.Contains(EventaRoles.Organizer),
            roles.ToArray());
    }

    public async Task<UserContext> RequireAsync()
    {
        var context = await GetAsync();
        return context ?? throw new UnauthorizedAccessException();
    }
}
