using BookshopApp.Repository.Entities;

namespace BookshopApp.Services.Email;

// Builds and queues the emails customers (and newly promoted admins) get.
// Call only after the change is saved. Entities must have User and Book loaded
// (a Loan its Request, a Refund its Purchase).
public interface INotifications
{
    void RequestApproved(Request request);
    void RequestRejected(Request request, bool bookArchived);
    void RefundDecided(Refund refund);
    void LoanDueSoon(Loan loan);
    void LoanOverdue(Loan loan);
    void ReturnAccepted(Loan loan);
    void ReturnRejected(Loan loan, bool overdue);
    void PromotedToAdmin(User user);
}
