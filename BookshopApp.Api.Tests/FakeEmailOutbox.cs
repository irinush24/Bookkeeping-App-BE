using System.Collections.Concurrent;
using BookshopApp.Services.Email;

namespace BookshopApp.Api.Tests;

// Records queued emails instead of sending them, so tests can check them straight away.
public class FakeEmailOutbox : IEmailOutbox
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public IReadOnlyList<EmailMessage> Sent => _sent.ToList();

    public IReadOnlyList<EmailMessage> To(string email) => Sent.Where(m => m.To == email).ToList();

    public void Enqueue(EmailMessage message) => _sent.Enqueue(message);

    public void Clear() => _sent.Clear();
}
