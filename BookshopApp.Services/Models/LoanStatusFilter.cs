namespace BookshopApp.Services.Models;

// ?status= on GET /api/loans/mine; omitted means all loans.
public enum LoanStatusFilter
{
    Active,
    Returned
}
