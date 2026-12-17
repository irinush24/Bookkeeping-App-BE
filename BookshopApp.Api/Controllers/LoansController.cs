using Bookshop_App_BE.Auth;
using BookshopApp.Services.Interfaces;
using BookshopApp.Services.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookshop_App_BE.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class LoansController(ILoanService loanService) : ControllerBase
{
    // ?status=active|returned; omitted = all
    [HttpGet("mine")]
    public Task<IReadOnlyList<LoanModel>> Mine([FromQuery] LoanStatusFilter? status) =>
        loanService.GetForUserAsync(User.GetUserId(), status);

    // Customers say they returned a book; an admin confirms
    [HttpPost("{id:int}/return")]
    public Task<LoanModel> Return(int id) => loanService.ReturnAsync(User.GetUserId(), id);

    // One extra 14 days per loan, while not overdue
    [HttpPost("{id:int}/extend")]
    public Task<LoanModel> Extend(int id) => loanService.ExtendAsync(User.GetUserId(), id);

    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/accept-return")]
    public Task<LoanModel> AcceptReturn(int id) => loanService.AcceptReturnAsync(id);

    [Authorize(Roles = "Admin")]
    [HttpPost("{id:int}/reject-return")]
    public Task<LoanModel> RejectReturn(int id) => loanService.RejectReturnAsync(id);

    // All active loans; ?overdue=true for late ones, ?returnPending=true for returns awaiting confirmation (oldest first)
    [Authorize(Roles = "Admin")]
    [HttpGet]
    public Task<IReadOnlyList<LoanModel>> Active([FromQuery] bool overdue = false, [FromQuery] bool returnPending = false) =>
        loanService.GetActiveAsync(overdue, returnPending);
}
