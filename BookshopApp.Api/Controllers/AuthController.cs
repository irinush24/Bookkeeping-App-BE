using System.Security.Claims;
using Bookshop_App_BE.ApiModels;
using Bookshop_App_BE.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;

namespace Bookshop_App_BE.Controllers;

[Route("api/[controller]")]
[ApiController]
public class AuthController(IAuthService authService, IUserService userService) : ControllerBase
{
    // Validates the Google token from the React app, saves the user and signs them in with a cookie
    [HttpPost("verify")]
    public async Task<IActionResult> VerifyToken([FromBody] GoogleTokenRequest request)
    {
        if(string.IsNullOrEmpty(request.Token))
        {
            return BadRequest("Token is missing");
        }

        var result = await authService.ValidateGoogleTokenAsync(request.Token);

        if(!result.IsValid)
            return Unauthorized(result.ErrorMessage);

        var user = await userService.SignInWithGoogleAsync(result);
        await SignInAsync(user);

        return Ok(user);
    }

    // Exposes the public Desktop OAuth Client ID so the WinForms app doesn't hardcode it
    [HttpGet("desktop-config")]
    public IActionResult DesktopConfig()
    {
        if (string.IsNullOrWhiteSpace(authService.DesktopClientId))
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "Desktop Google sign-in is not configured (missing Authentication:Google:DesktopClientId).");

        return Ok(new { clientId = authService.DesktopClientId });
    }

    // Exchanges a Desktop PKCE authorization code with Google (keeping DesktopClientSecret server-side)
    [HttpPost("google-desktop")]
    public async Task<IActionResult> GoogleDesktop([FromBody] GoogleDesktopAuthRequest request)
    {
        var result = await authService.ExchangeDesktopCodeAsync(request.Code, request.CodeVerifier, request.RedirectUri);

        if (!result.IsValid)
            return Unauthorized(result.ErrorMessage);

        var user = await userService.SignInWithGoogleAsync(result);
        await SignInAsync(user);

        return Ok(user);
    }

    // Lets the React app restore the session after a page refresh
    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await userService.GetByIdAsync(userId);

        if (user is null)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Unauthorized();
        }

        return Ok(user);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    private Task SignInAsync(UserModel user) =>
        HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, UserPrincipal.Create(user));
}
