using System.Globalization;
using System.Net;
using BookshopApp.Repository.Entities;

namespace BookshopApp.Services.Email;

public class Notifications(IEmailOutbox outbox, EmailOptions options) : INotifications
{
    public void RequestApproved(Request request)
    {
        var title = Html(request.Book.Title);

        if (request.Type == RequestType.Borrow && request.Loan is not null)
        {
            Send(request.User, $"Your borrow request for {request.Book.Title} was approved",
                $"<p>Your request to borrow <strong>{title}</strong> was approved. " +
                $"Please return it by <strong>{Date(request.Loan.DueAt)}</strong>.</p>" +
                $"<p>You can extend the loan once by {Loan.ExtensionDays} days, as long as it isn't overdue.</p>");
            return;
        }

        var copies = request.Quantity == 1 ? "" : $"{request.Quantity} copies of ";
        var total = request.PurchasePrice is { } price
            ? $" Total: <strong>{Money(price * request.Quantity)}</strong>."
            : "";
        Send(request.User, $"Your purchase of {request.Book.Title} was approved",
            $"<p>Your purchase of {copies}<strong>{title}</strong> was approved.{total}</p>" +
            $"<p>You can ask for a refund within {Refund.WindowDays} days.</p>");
    }

    public void RequestRejected(Request request, bool bookArchived)
    {
        var kind = request.Type == RequestType.Borrow ? "borrow" : "purchase";
        var reason = bookArchived
            ? " because the book is no longer available"
            : "";
        Send(request.User, $"Your {kind} request for {request.Book.Title} was rejected",
            $"<p>Your {kind} request for <strong>{Html(request.Book.Title)}</strong> was rejected{reason}.</p>");
    }

    public void RefundDecided(Refund refund)
    {
        var purchase = refund.Purchase;
        var title = Html(purchase.Book.Title);

        if (refund.Status == RequestStatus.Approved)
        {
            var amount = refund.Amount is { } a ? $" You'll get back <strong>{Money(a)}</strong>." : "";
            Send(purchase.User, $"Your refund for {purchase.Book.Title} was approved",
                $"<p>Your refund for <strong>{title}</strong> was approved.{amount}</p>");
        }
        else
        {
            Send(purchase.User, $"Your refund for {purchase.Book.Title} was rejected",
                $"<p>Your refund for <strong>{title}</strong> was rejected.</p>");
        }
    }

    public void LoanDueSoon(Loan loan)
    {
        var extend = loan.ExtendedAt is null
            ? $"<p>Need more time? You can extend this loan once by {Loan.ExtensionDays} days before it's due.</p>"
            : "";
        Send(loan.Request.User, $"{loan.Request.Book.Title} is due on {Date(loan.DueAt)}",
            $"<p>A reminder that <strong>{Html(loan.Request.Book.Title)}</strong> is due back on " +
            $"<strong>{Date(loan.DueAt)}</strong>.</p>{extend}");
    }

    public void LoanOverdue(Loan loan)
    {
        Send(loan.Request.User, $"{loan.Request.Book.Title} is overdue",
            $"<p><strong>{Html(loan.Request.Book.Title)}</strong> was due back on <strong>{Date(loan.DueAt)}</strong> " +
            "and is now overdue. Please return it as soon as you can.</p>" +
            "<p>You can't borrow other books until it's back.</p>");
    }

    public void ReturnAccepted(Loan loan)
    {
        Send(loan.Request.User, $"{loan.Request.Book.Title} return confirmed",
            $"<p>We've got <strong>{Html(loan.Request.Book.Title)}</strong> back. Your loan is closed. Thanks!</p>");
    }

    public void ReturnRejected(Loan loan, bool overdue)
    {
        var due = overdue
            ? $"It was due back on <strong>{Date(loan.DueAt)}</strong> and is now overdue, so you can't borrow other books until it's back."
            : $"It's due back on <strong>{Date(loan.DueAt)}</strong>.";
        Send(loan.Request.User, $"{loan.Request.Book.Title} return not received",
            $"<p>We haven't received <strong>{Html(loan.Request.Book.Title)}</strong> yet, so your loan is still open. " +
            $"{due}</p>" +
            "<p>If you think this is a mistake, please contact the shop.</p>");
    }

    public void PromotedToAdmin(User user)
    {
        Send(user, "You're now a Bookshop admin",
            "<p>Your account now has admin rights. You can approve requests, manage books and genres, " +
            "and see the dashboard.</p>");
    }

    private void Send(User to, string subject, string content)
    {
        var link = string.IsNullOrWhiteSpace(options.AppUrl)
            ? ""
            : $"<p><a href=\"{Html(options.AppUrl)}\">Open the Bookshop</a></p>";
        var body = $"<p>Hi {Html(to.Name)},</p>{content}{link}<p>— {Html(options.FromName)}</p>";

        outbox.Enqueue(new EmailMessage(to.Email, subject, body));
    }

    private static string Html(string text) => WebUtility.HtmlEncode(text);

    private static string Date(DateTime utc) => utc.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);
}
