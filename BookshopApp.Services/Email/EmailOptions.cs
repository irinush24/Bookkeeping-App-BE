using MailKit.Security;

namespace BookshopApp.Services.Email;

// Bound from the "Email" config section. Keep Smtp:Password in user secrets or Email__Smtp__Password.
public class EmailOptions
{
    public string FromAddress { get; set; } = "no-reply@bookshop.local";
    public string FromName { get; set; } = "Bookshop";

    // The React app's address; when set, every email links to it.
    public string? AppUrl { get; set; }

    public SmtpOptions Smtp { get; set; } = new();

    // Without an SMTP host emails are only written to the log (handy in development).
    public bool SendsRealEmail => !string.IsNullOrWhiteSpace(Smtp.Host);
}

public class SmtpOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public SecureSocketOptions Security { get; set; } = SecureSocketOptions.StartTls;
}
