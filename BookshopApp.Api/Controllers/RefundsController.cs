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
public class RefundsController(IRefundService refundService) : ControllerBase
{
    // Customers ask; an admin approves once the book is back
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateRefundRequest body)
    {
        var refund = await refundService.CreateAsync(User.GetUserId(), body.PurchaseId!.Value, body.Reason);
        return StatusCode(StatusCodes.Status201Created, refund);
    }

    [HttpGet("mine")]
    public Task<IReadOnlyList<RefundModel>> Mine() => refundService.GetForUserAsync(User.GetUserId());

    [HttpPost("{id:int}/cancel")]
    public Task<RefundModel> Cancel(int id) => refundService.CancelAsync(User.GetUserId(), id);

    [Authorize(Roles = "Admin")]
    [HttpGet]
    public Task<IReadOnlyList<RefundModel>> Queue([FromQuery] RequestStatus status = RequestStatus.Pending) =>
        refundService.GetByStatusAsync(status);

    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/approve")]
    public Task<RefundModel> Approve(int id) => refundService.ApproveAsync(User.GetUserId(), id);

    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/reject")]
    public Task<RefundModel> Reject(int id) => refundService.RejectAsync(User.GetUserId(), id);
}
