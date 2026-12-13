using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookshop_App_BE.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Roles = "Admin")]
public class AdminController(IStatsService statsService) : ControllerBase
{
    // ?from=YYYY-MM-DD&to=YYYY-MM-DD (UTC days, both included); defaults to the last 30 days
    [HttpGet("stats")]
    public Task<DashboardModel> Stats([FromQuery] DateOnly? from, [FromQuery] DateOnly? to) =>
        statsService.GetDashboardAsync(from, to);
}
