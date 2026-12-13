using BookshopApp.Services.Interfaces;

namespace Bookshop_App_BE.Email;

// Checks for due-soon and overdue loans at start-up and then every hour,
// so a host that sleeps when idle still catches up when it wakes.
public class LoanReminderWorker(IServiceScopeFactory scopes, ILogger<LoanReminderWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var reminders = scope.ServiceProvider.GetRequiredService<ILoanReminderService>();
                var queued = await reminders.SendRemindersAsync(stoppingToken);
                if (queued > 0)
                    logger.LogInformation("Queued {Count} loan reminder emails", queued);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Loan reminder run failed");
            }
        } while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
