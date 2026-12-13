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

    // Customers return their own books
    [HttpPost("{id:int}/return")]
    public Task<LoanModel> Return(int id) => loanService.ReturnAsync(User.GetUserId(), id);

    // One extra 14 days per loan, while not overdue
    [HttpPost("{id:int}/extend")]
    public Task<LoanModel> Extend(int id) => loanService.ExtendAsync(User.GetUserId(), id);

    // All active loans, or only the overdue ones with ?overdue=true
    [Authorize(Roles = "Admin")]
    [HttpGet]
    public Task<IReadOnlyList<LoanModel>> Active([FromQuery] bool overdue = false) =>
        loanService.GetActiveAsync(overdue);
}
