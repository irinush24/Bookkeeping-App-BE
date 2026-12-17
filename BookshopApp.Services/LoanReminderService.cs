using BookshopApp.Repository;
using BookshopApp.Repository.Entities;
using BookshopApp.Services.Email;
using BookshopApp.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Services;

public class LoanReminderService(BookshopDbContext db, TimeProvider time, INotifications notifications) : ILoanReminderService
{
    public async Task<int> SendRemindersAsync(CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var soon = now.AddDays(Loan.ReminderDaysBefore);

        // An overdue loan gets only the overdue email, even if its reminder was never sent
        var loans = await db.Loans
            .Include(l => l.Request).ThenInclude(r => r.Book)
            .Include(l => l.Request).ThenInclude(r => r.User)
            .Where(l => l.ReturnedAt == null && l.ReturnRequestedAt == null &&
                        ((now > l.DueAt && l.OverdueNoticeSentAt == null) ||
                         (now <= l.DueAt && l.DueAt <= soon && l.DueReminderSentAt == null)))
            .ToListAsync(cancellationToken);

        foreach (var loan in loans)
        {
            if (now > loan.DueAt)
                loan.OverdueNoticeSentAt = now;
            else
                loan.DueReminderSentAt = now;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A loan was returned or extended meanwhile; the next run picks up whatever still applies
            return 0;
        }

        // Queued only once the stamps are saved, so a failed save never sends a duplicate later
        foreach (var loan in loans)
        {
            if (loan.OverdueNoticeSentAt == now)
                notifications.LoanOverdue(loan);
            else
                notifications.LoanDueSoon(loan);
        }

        return loans.Count;
    }
}
