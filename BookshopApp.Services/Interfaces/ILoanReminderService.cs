namespace BookshopApp.Services.Interfaces;

public interface ILoanReminderService
{
    // Queues "due soon" and "overdue" emails not sent yet; returns how many were queued.
    Task<int> SendRemindersAsync(CancellationToken cancellationToken = default);
}
