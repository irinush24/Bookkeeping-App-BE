using System.Security.Claims;

namespace Bookshop_App_BE.Auth;

public static class ClaimsPrincipalExtensions
{
    // Only call on [Authorize] endpoints: the cookie always carries the user id there.
    public static int GetUserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
