# Email notifications

Date: 2026-12-13

## Why
Buys, borrows and refunds wait for an admin. Customers shouldn't have to keep
checking the app to see what happened, and should be reminded to return books
on time. Admins get no emails, except one: the first time a sign-in makes
someone an admin because their address is listed in `Admin:Emails`.

## Emails
To the customer:
- Buy or borrow approved (a borrow says the due date).
- Request rejected — by an admin, or because the book was archived.
- Refund approved (with the amount) or rejected.
- Loan due within 2 days — sent once per due date; mentions the one
  extension if it's still unused. Extending clears it so the new due date
  gets its own reminder.
- Loan overdue — sent once; says new borrows are blocked until it's back.

To the new admin:
- "You're now an admin" — when a sign-in changes a user's role to Admin
  because of `Admin:Emails` (new users included). Role changes through the
  role endpoint send nothing.

Customer cancellations send nothing — the customer did it.

## Rules
- An email never blocks or fails the action. The action saves first; the
  email is queued after, and send errors are only logged.
- Sending runs in the background (an in-process queue), so SMTP latency
  never slows a request. Mail queued at the moment the API stops is lost;
  that's accepted.
- Book titles and names are HTML-encoded in templates.

## How it's built
- `IEmailOutbox.Enqueue(message)` is what services call. Production: a
  channel drained by a hosted service that sends through `IEmailSender`.
- `IEmailSender`: `SmtpEmailSender` (MailKit) when `Email:Smtp:Host` is set,
  otherwise `LogEmailSender`, which writes the email to the log — so
  development needs no mail account.
- `Notifications` builds each email (subject + HTML) and enqueues it.
- `LoanReminderService.SendRemindersAsync()` finds due-soon and overdue
  loans not yet notified, queues the emails and stamps
  `Loan.DueReminderSentAt` / `Loan.OverdueNoticeSentAt` (new nullable
  columns, one migration). A hosted service runs it at start-up and then
  every hour, so a host that sleeps still catches up when it wakes.
- Config section `Email`: `FromAddress`, `FromName`, `AppUrl` (optional link
  in every email), `Smtp: Host, Port (587), Username, Password, UseStartTls (true)`.
  Password goes in user secrets / environment variables.

## Approaches considered
1. Send inline right after each save — simplest, but every approval waits on
   the mail server and a slow server slows the admin queue.
2. **In-process background queue (picked)** — no waiting, no new
   infrastructure; loses mail only if the API stops mid-queue.
3. Outbox table + worker — survives restarts, but a new table and polling
   for a small shop's notification mail is more than it needs.

## Tests
Tests swap `IEmailOutbox` for a fake that records messages, remove the
hosted workers, and call `LoanReminderService` directly with the fake clock.
