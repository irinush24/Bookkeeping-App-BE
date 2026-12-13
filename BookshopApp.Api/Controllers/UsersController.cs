using Bookshop_App_BE.ApiModels;
using Bookshop_App_BE.Auth;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Exceptions;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookshop_App_BE.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Roles = "Admin")]
public class UsersController(
    IUserService userService, ILoanService loanService, IRefundService refundService, IRequestService requestService)
    : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<UserModel>> Search([FromQuery] string? search) => userService.SearchAsync(search);

    // The change applies on the user's next request (see UserPrincipal.ValidateAsync).
    [HttpPut("{id:int}/role")]
    public Task<UserModel> ChangeRole(int id, [FromBody] ChangeRoleRequest request) =>
        userService.ChangeRoleAsync(User.GetUserId(), id, request.Role!.Value);

    // One user's history, as they see it in their own /mine lists. ?status=Active|Returned; omitted = all
    [HttpGet("{id:int}/loans")]
    public async Task<IReadOnlyList<LoanModel>> Loans(int id, [FromQuery] LoanStatusFilter? status)
    {
        await EnsureExistsAsync(id);
        return await loanService.GetForUserAsync(id, status);
    }

    [HttpGet("{id:int}/refunds")]
    public async Task<IReadOnlyList<RefundModel>> Refunds(int id)
    {
        await EnsureExistsAsync(id);
        return await refundService.GetForUserAsync(id);
    }

    // Purchase history is ?type=Buy&status=Approved
    [HttpGet("{id:int}/requests")]
    public async Task<IReadOnlyList<RequestModel>> Requests(int id, [FromQuery] RequestType? type, [FromQuery] RequestStatus? status)
    {
        await EnsureExistsAsync(id);
        return await requestService.GetForUserAsync(id, type, status);
    }

    // An empty list would hide a wrong id
    private async Task EnsureExistsAsync(int id)
    {
        if (await userService.GetByIdAsync(id) is null)
            throw new NotFoundException($"User {id} not found.");
    }
}
