# Email Notifications Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Email customers when their requests/refunds are decided and when loans are due or overdue, and email a user the first time config makes them an admin.

**Architecture:** Services call `INotifications` after a successful save; it builds subject + HTML and calls `IEmailOutbox.Enqueue`. In production the outbox is a `Channel` drained by a hosted service that sends through `IEmailSender` (MailKit SMTP, or the log when no SMTP host is configured). A second hosted service runs `ILoanReminderService` hourly.

**Tech Stack:** ASP.NET Core 10, EF Core 10 (Npgsql), MailKit, xUnit + WebApplicationFactory + FakeTimeProvider.

**Spec:** `docs/superpowers/specs/2026-12-13-email-notifications-design.md`

## Global Constraints

- An email never fails or blocks the action: enqueue only after the save succeeded; send errors are logged, never thrown to the caller.
- Admins get no emails except the config promotion email.
- Customer cancellations send nothing. Role changes via the role endpoint send nothing.
- Due-soon window: due within 2 days (`DueAt <= now + 2 days`, not yet overdue).
- Book titles, names and refund amounts are HTML-encoded in templates.
- Config section `Email`: `FromAddress`, `FromName` (default "Bookshop"), `AppUrl` (optional), `Smtp: Host, Port (587), Username, Password, Security (StartTls)`.
- The user commits; plan has no commit steps.

## Review Focus

- A book archived with several pending requests from different customers → one rejection email per request, each to its own customer.
- Extending a loan after the due-soon reminder went out → a new reminder for the new due date (`DueReminderSentAt` cleared).
- A loan that is already overdue when first seen by the job → only the overdue email, not also a due-soon one.
- Running the reminder job twice → no duplicate emails.
- An admin listed in config signing in again → no second promotion email.

---

### Task 1: Email plumbing (outbox, senders, options)

**Files:**
- Create: `BookshopApp.Services/Email/EmailMessage.cs`, `IEmailOutbox.cs`, `IEmailSender.cs`, `EmailOptions.cs`, `ChannelEmailOutbox.cs`, `LogEmailSender.cs`, `SmtpEmailSender.cs`
- Create: `BookshopApp.Api/Email/EmailDeliveryWorker.cs`
- Modify: `BookshopApp.Services/BookshopApp.Services.csproj` (add MailKit), `BookshopApp.Api/Program.cs`, `BookshopApp.Api/appsettings.json`
- Modify: `BookshopApp.Api.Tests/ApiFactory.cs` (FakeEmailOutbox, remove hosted workers)

**Interfaces:**
- Produces: `record EmailMessage(string To, string Subject, string HtmlBody)`; `IEmailOutbox.Enqueue(EmailMessage)`; `IEmailSender.SendAsync(EmailMessage, CancellationToken)`; `ChannelEmailOutbox.ReadAllAsync(CancellationToken)`; `ApiFactory.Emails` (`FakeEmailOutbox` with `IReadOnlyList<EmailMessage> Sent`, `To(string email)`).

- [ ] Add MailKit; implement senders. `SmtpEmailSender` connects with `Smtp.Security`, authenticates only when `Username` is set.
- [ ] Register: outbox singleton, sender chosen by whether `Email:Smtp:Host` is set, `EmailDeliveryWorker` hosted service catching and logging each send failure.
- [ ] ApiFactory swaps in `FakeEmailOutbox` and removes `IHostedService` registrations of the two workers.
- [ ] Run `dotnet test` → all existing tests still pass.

### Task 2: Notifications on decisions and promotion

**Files:**
- Create: `BookshopApp.Services/Email/INotifications.cs`, `Notifications.cs`
- Modify: `RequestService.cs` (approve, reject), `BookService.cs` (archive), `RefundService.cs` (approve, reject), `UserService.cs` (sign-in promotion)
- Test: `BookshopApp.Api.Tests/NotificationTests.cs`

**Interfaces:**
- Produces: `INotifications` with `RequestApproved(Request)`, `RequestRejected(Request, bool bookArchived)`, `RefundDecided(Refund)`, `LoanDueSoon(Loan)`, `LoanOverdue(Loan)`, `PromotedToAdmin(User)`. Each takes entities with `User`/`Book` (and `Loan`/`Purchase`) loaded.

- [ ] Tests (fail first):
  - `ApprovingBorrow_EmailsCustomerWithDueDate` — subject contains "approved", body contains the title and `15 December 2026` (clock 1 Dec + 14).
  - `ApprovingBuy_EmailsCustomer`
  - `RejectingRequest_EmailsCustomer`
  - `ArchivingBook_EmailsEachPendingCustomer` — two customers, two emails, body mentions the book is no longer available.
  - `CancellingRequest_SendsNothing`
  - `ApprovingRefund_EmailsAmount` (2 copies × 10 → `20.00`), `RejectingRefund_EmailsCustomer`
  - `ConfigAdmin_FirstSignIn_GetsPromotionEmail`, `ConfigAdmin_SecondSignIn_NoEmail`, `RoleEndpoint_SendsNothing`
  - `FailedApproval_SendsNothing` (out of stock → 409, no email)
- [ ] Implement; call notifications after the successful save only. Archive loads pending requests with `User`.
- [ ] Run `dotnet test --filter NotificationTests` → pass.

### Task 3: Loan reminders

**Files:**
- Modify: `BookshopApp.Repository/Entities/Loan.cs` (`DateTime? DueReminderSentAt`, `DateTime? OverdueNoticeSentAt`, `const int ReminderDaysBefore = 2`)
- Create: migration `AddLoanReminders`
- Create: `BookshopApp.Services/Interfaces/ILoanReminderService.cs`, `BookshopApp.Services/LoanReminderService.cs`, `BookshopApp.Api/Email/LoanReminderWorker.cs`
- Modify: `LoanService.ExtendAsync` (clear `DueReminderSentAt`)
- Test: `BookshopApp.Api.Tests/LoanReminderTests.cs`

**Interfaces:**
- Produces: `ILoanReminderService.SendRemindersAsync() -> Task<int>` (emails queued).

- [ ] Tests (fail first): `DueInTwoDays_SendsReminderOnce`, `DueInThreeDays_SendsNothing`, `Overdue_SendsNoticeOnce_NotReminder`, `ReminderThenOverdue_SendsBoth`, `Returned_SendsNothing`, `ExtendAfterReminder_RemindsAgainForNewDate`, `Reminder_MentionsExtensionOnlyWhenUnused`.
- [ ] Implement service; worker runs it at start and every hour, logging failures.
- [ ] `dotnet ef migrations add AddLoanReminders -p BookshopApp.Repository -s BookshopApp.Api`.
- [ ] Run full `dotnet test` → all pass.
