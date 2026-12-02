using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookshopApp.Api.Tests;

// Endpoints that rely only on the cookie's claims, to test authorization without real feature endpoints.
[Route("api/test-only")]
[ApiController]
public class TestOnlyController : ControllerBase
{
    [Authorize]
    [HttpGet("user")]
    public IActionResult UserOnly() => Ok();

    [Authorize(Roles = "Admin")]
    [HttpGet("admin")]
    public IActionResult AdminOnly() => Ok();
}
