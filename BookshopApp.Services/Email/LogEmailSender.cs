using Microsoft.Extensions.Logging;

namespace BookshopApp.Services.Email;

// Used when no SMTP host is configured: shows what would have been sent.
public class LogEmailSender(ILogger<LogEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        logger.LogInformation("Email (not sent, no SMTP host configured) to {To}: {Subject}\n{Body}",
            message.To, message.Subject, message.HtmlBody);
        return Task.CompletedTask;
    }
}
