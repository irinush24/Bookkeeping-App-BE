using Bookshop_App_BE.ApiModels;
using Bookshop_App_BE.Auth;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookshop_App_BE.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class RequestsController(IRequestService requestService) : ControllerBase
{
    // Customers and admins alike can borrow or buy
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateRequestRequest body)
    {
        var request = await requestService.CreateAsync(User.GetUserId(), body.BookId!.Value, body.Type!.Value);
        return StatusCode(StatusCodes.Status201Created, request);
    }

    [HttpGet("mine")]
    public Task<IReadOnlyList<RequestModel>> Mine() => requestService.GetForUserAsync(User.GetUserId());

    [HttpPost("{id:int}/cancel")]
    public Task<RequestModel> Cancel(int id) => requestService.CancelAsync(User.GetUserId(), id);

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public Task<IReadOnlyList<RequestModel>> Queue([FromQuery] RequestStatus status = RequestStatus.Pending) =>
        requestService.GetByStatusAsync(status);

    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/approve")]
    public Task<RequestModel> Approve(int id) => requestService.ApproveAsync(User.GetUserId(), id);

    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/reject")]
    public Task<RequestModel> Reject(int id) => requestService.RejectAsync(User.GetUserId(), id);
}
