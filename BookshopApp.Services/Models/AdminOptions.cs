namespace BookshopApp.Services.Models;

// Bound from the "Admin" config section. Listed emails become Admin when they sign in.
// Keep real emails in user secrets or environment variables (Admin__Emails__0), not in appsettings.
public class AdminOptions
{
    public string[] Emails { get; set; } = [];

    public bool IsAdminEmail(string email) =>
        Emails.Any(e => e.Trim().Equals(email, StringComparison.OrdinalIgnoreCase));
}
