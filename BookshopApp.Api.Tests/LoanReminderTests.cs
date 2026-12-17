using System.Net.Http.Json;
using BookshopApp.Services.Models;

namespace BookshopApp.Api.Tests;

// Loans are approved on 1 December 09:00 and due on 15 December 09:00.
public class LoanReminderTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<int> BorrowAsync()
    {
        var ana = await _factory.SignedInClientAsync("ana");
        var bookId = await _factory.AddBookAsync("Dune");
        var request = await (await ana.PostAsJsonAsync("/api/requests", new { bookId, type = "Borrow" }))
            .Content.ReadFromJsonAsync<RequestModel>();
        var approved = await (await _factory.SignedInClientAsync("admin", admin: true))
            .PostAsync($"/api/requests/{request!.Id}/approve", null);
        var loanId = (await approved.Content.ReadFromJsonAsync<RequestModel>())!.LoanId!.Value;
        // Only reminder emails from here on
        _factory.Emails.Clear();
        return loanId;
    }

    private void MoveTo(int day, int hour = 9) =>
        _factory.Time.SetUtcNow(new DateTimeOffset(2026, 12, day, hour, 0, 0, TimeSpan.Zero));

    private IReadOnlyList<string> Subjects() => _factory.Emails.To("ana@example.com").Select(e => e.Subject).ToList();

    [Fact]
    public async Task Due_in_two_days_sends_one_reminder()
    {
        await BorrowAsync();
        MoveTo(13);

        await _factory.RunLoanRemindersAsync();
        await _factory.RunLoanRemindersAsync();

        Assert.Equal(["Dune is due on 15 December 2026"], Subjects());
    }

    [Fact]
    public async Task Due_in_more_than_two_days_sends_nothing()
    {
        await BorrowAsync();
        MoveTo(13, hour: 8);

        await _factory.RunLoanRemindersAsync();

        Assert.Empty(_factory.Emails.Sent);
    }

    [Fact]
    public async Task Overdue_loan_seen_first_gets_only_the_overdue_notice_once()
    {
        await BorrowAsync();
        MoveTo(16);

        await _factory.RunLoanRemindersAsync();
        await _factory.RunLoanRemindersAsync();

        var email = Assert.Single(_factory.Emails.To("ana@example.com"));
        Assert.Equal("Dune is overdue", email.Subject);
        Assert.Contains("can't borrow", email.HtmlBody);
    }

    [Fact]
    public async Task Reminder_then_overdue_sends_both()
    {
        await BorrowAsync();
        MoveTo(14);
        await _factory.RunLoanRemindersAsync();
        MoveTo(16);
        await _factory.RunLoanRemindersAsync();

        Assert.Equal(["Dune is due on 15 December 2026", "Dune is overdue"], Subjects());
    }

    [Fact]
    public async Task Returned_loan_sends_nothing()
    {
        var loanId = await BorrowAsync();
        var ana = await _factory.SignedInClientAsync("ana");
        await _factory.ReturnLoanAsync(ana, loanId);
        _factory.Emails.Clear();
        MoveTo(16);

        await _factory.RunLoanRemindersAsync();

        Assert.Empty(_factory.Emails.Sent);
    }

    [Fact]
    public async Task Extending_after_the_reminder_reminds_again_for_the_new_date_without_the_extension_hint()
    {
        var loanId = await BorrowAsync();
        MoveTo(13);
        await _factory.RunLoanRemindersAsync();
        Assert.Contains("extend this loan", Assert.Single(_factory.Emails.Sent).HtmlBody);

        var ana = await _factory.SignedInClientAsync("ana");
        (await ana.PostAsync($"/api/loans/{loanId}/extend", null)).EnsureSuccessStatusCode();
        await _factory.RunLoanRemindersAsync();
        Assert.Single(_factory.Emails.Sent);

        MoveTo(27);
        await _factory.RunLoanRemindersAsync();

        Assert.Equal(["Dune is due on 15 December 2026", "Dune is due on 29 December 2026"], Subjects());
        Assert.DoesNotContain("extend this loan", _factory.Emails.Sent[1].HtmlBody);
    }

    [Fact]
    public async Task Pending_return_sends_nothing()
    {
        var loanId = await BorrowAsync();
        var ana = await _factory.SignedInClientAsync("ana");
        (await ana.PostAsync($"/api/loans/{loanId}/return", null)).EnsureSuccessStatusCode();
        MoveTo(16);

        await _factory.RunLoanRemindersAsync();

        Assert.Empty(_factory.Emails.To("ana@example.com"));
    }
}
