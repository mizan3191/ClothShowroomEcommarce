using System.Security.Claims;
using ClothShowroom.Domain.Security;
using Microsoft.AspNetCore.Authorization;

namespace ClothShowroom.Web.Security;

/// <summary>Requires the signed-in staff member to have access to the requested workspace page.</summary>
public sealed class PageAccessRequirement : IAuthorizationRequirement
{
    public static readonly PageAccessRequirement Instance = new();
}

/// <summary>
/// Resolves the page key from the request path and checks the "page" claims issued at sign-in.
/// Admins always pass. Users with the wildcard claim pass everything.
/// </summary>
public sealed class PageAccessHandler : AuthorizationHandler<PageAccessRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PageAccessRequirement requirement)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated != true) return Task.CompletedTask;

        if (user.IsInRole("Admin") || user.HasClaim(StaffPages.ClaimType, StaffPages.All))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var path = (context.Resource as HttpContext)?.Request.Path.Value;
        var requiredKeys = StaffPages.KeysForPath(path);
        if (requiredKeys.Length == 0) return Task.CompletedTask;

        if (requiredKeys.Any(key => user.HasClaim(StaffPages.ClaimType, key)))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}

public static class StaffPageAccess
{
    public static bool Can(ClaimsPrincipal? user, string key)
    {
        if (user?.Identity?.IsAuthenticated != true) return false;
        return user.IsInRole("Admin")
               || user.HasClaim(StaffPages.ClaimType, StaffPages.All)
               || user.HasClaim(StaffPages.ClaimType, key);
    }
}
