using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;

namespace Bookshop_App_BE.Auth;

public static class UserPrincipal
{
    public static ClaimsPrincipal Create(UserModel user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.Name),
            new(ClaimTypes.Role, user.Role),
        };

        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    // Runs on every request with a cookie: deleted users are signed out and role changes apply immediately
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var userService = context.HttpContext.RequestServices.GetRequiredService<IUserService>();
        var userId = int.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
        var user = await userService.GetByIdAsync(userId);

        if (user is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        if (context.Principal!.FindFirstValue(ClaimTypes.Role) != user.Role)
        {
            context.ReplacePrincipal(Create(user));
            context.ShouldRenew = true;
        }
    }
}
