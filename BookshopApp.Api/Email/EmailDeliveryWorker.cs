using BookshopApp.Services.Email;

namespace Bookshop_App_BE.Email;

// Sends queued emails one by one. A failed send is logged and dropped; it never reaches the user's action.
public class EmailDeliveryWorker(ChannelEmailOutbox outbox, IEmailSender sender, ILogger<EmailDeliveryWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in outbox.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await sender.SendAsync(message, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Could not send email '{Subject}' to {To}", message.Subject, message.To);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The API is stopping
        }
    }
}
