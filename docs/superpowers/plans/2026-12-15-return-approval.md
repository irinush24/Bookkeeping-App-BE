# Return Approval Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A customer's return only marks a loan "return pending"; an admin accepts (closes loan, stock +1) or rejects it.

**Architecture:** One nullable `Loan.ReturnRequestedAt` column. `LoanService` gains admin `AcceptReturnAsync` / `RejectReturnAsync`; every overdue check uses `(ReturnRequestedAt ?? now) > DueAt`. New admin endpoints on `LoansController`.

**Tech Stack:** ASP.NET Core, EF Core + Postgres (xmin concurrency), xUnit integration tests via `ApiFactory`.

**Spec:** `docs/superpowers/specs/2026-12-15-return-approval-design.md`

## Global Constraints

- The user commits themselves: **no commit steps; never run `git commit`.** Leave changes in the working tree.
- Overdue rule, everywhere: `ReturnedAt == null && (ReturnRequestedAt ?? now) > DueAt`.
- Accept/reject are admin-only (`[Authorize(Roles = "Admin")]`) and allowed only when `ReturnRequestedAt != null && ReturnedAt == null`; otherwise 409.
- A pending loan still counts toward `Loan.MaxActiveLoans` (no change needed: it has `ReturnedAt == null`).
- `?status=active|returned` on `/loans/mine` is unchanged; pending counts as active.

## Review Focus

1. Customer flags a return **after** the due date → still overdue and still blocked from borrowing until an admin accepts. (Task 3 test `Flagging_late_stays_overdue_until_accepted`)
2. Admin accepts a loan that was never flagged, or accepts twice → 409, stock unchanged. (Task 1 tests)
3. Reject past the due date → the loan is overdue again and the customer can flag again. (Task 2 test `Rejected_return_can_be_flagged_again`, Task 3 test `Rejected_after_due_date_is_overdue_again`)
4. A customer calling accept/reject → 403. (Task 1 & 2 tests)
5. Extend while a return is pending → 409, and `CanExtend` is false. (Task 3 test)

---

### Task 1: Customer flags, admin accepts

**Files:**
- Modify: `BookshopApp.Repository/Entities/Loan.cs` — add `public DateTime? ReturnRequestedAt { get; set; }` with comment "Set when the customer says they returned the book; cleared if an admin rejects it."
- Create: migration via `dotnet ef migrations add AddLoanReturnRequest --project BookshopApp.Repository --startup-project BookshopApp.Api`
- Modify: `BookshopApp.Services/Models/LoanModel.cs` — add `DateTime? ReturnRequestedAt` right after `ReturnedAt`; update the header comment.
- Modify: `BookshopApp.Services/Interfaces/ILoanService.cs`, `BookshopApp.Services/LoanService.cs`
- Modify: `BookshopApp.Api/Controllers/LoansController.cs`
- Modify: `BookshopApp.Api.Tests/ApiFactory.cs` — add test helper
- Test: `BookshopApp.Api.Tests/LoanEndpointTests.cs`, plus the call sites listed in Step 7

**Interfaces:**
- Produces:
  - `Task<LoanModel> ILoanService.ReturnAsync(int userId, int loanId)` — now only flags.
  - `Task<LoanModel> ILoanService.AcceptReturnAsync(int loanId)`
  - `POST /api/loans/{id}/accept-return` (Admin)
  - `Task ApiFactory.ReturnLoanAsync(HttpClient customer, int loanId)` — flags as customer, accepts as an `"admin"` client, `EnsureSuccessStatusCode` on both.
  - `private Task<Loan> LoanService.FindAsync(int loanId)` — any user's loan, 404 `"Loan not found"`.

- [ ] **Step 1: Write the failing tests** in `LoanEndpointTests` (replace `Return_sets_returned_at_and_restores_stock` and `Return_twice_returns_409`):
  - `Return_marks_pending_and_keeps_stock`: after flag → 200, `ReturnRequestedAt == now`, `ReturnedAt == null`, `StockAsync == 0`.
  - `Return_twice_returns_409`: second flag → 409.
  - `Accept_return_closes_loan_and_restores_stock`: flag, advance 1 day, admin accepts → 200, `ReturnedAt == now`, stock 1.
  - `Accept_unflagged_loan_returns_409`: admin accepts without flag → 409, stock 0.
  - `Accept_twice_returns_409`: second accept → 409, stock 1.
  - `Accept_as_customer_returns_403`.
  - `Accept_unknown_loan_returns_404`: `/api/loans/9999/accept-return` → 404.

- [ ] **Step 2: Run to verify they fail**
  Run: `dotnet test BookshopApp.Api.Tests --filter FullyQualifiedName~LoanEndpointTests`
  Expected: new tests FAIL (404 on `accept-return`; stock restored on flag).

- [ ] **Step 3: Add the column, migration and `LoanModel` field** (see Files). Map `ReturnRequestedAt` in `LoanService.ToModel`.

- [ ] **Step 4: Change `ReturnAsync`** — after the existing "already returned" check, 409 `"This return is already waiting for confirmation"` if `ReturnRequestedAt != null`; set `ReturnRequestedAt = now`; `SaveChangesAsync`, mapping `DbUpdateConcurrencyException` to 409 `"This loan was changed at the same time; try again"` (as `ExtendAsync` does). No stock change.

- [ ] **Step 5: Add `AcceptReturnAsync(int loanId)`** — `FindAsync`, then 409 `"This book has already been returned"` if `ReturnedAt != null`, 409 `"The customer hasn't returned this book yet"` if `ReturnRequestedAt == null`. Then move today's `ChangeStockAsync(+1, recheck: …)` block here unchanged, with the recheck also re-checking `ReturnRequestedAt == null` (same 409) after reload. Add the endpoint `[Authorize(Roles = "Admin")] [HttpPost("{id:int}/accept-return")]`. Update the `Return` endpoint comment to "Customers say they returned a book; an admin confirms".

- [ ] **Step 6: Run the Step 1 tests** — expected PASS.

- [ ] **Step 7: Add `ApiFactory.ReturnLoanAsync` and switch the old call sites** that expect a closed loan to it:
  `HistoryTests.cs:31`, `UserHistoryTests.cs:42`, `LoanExtensionTests.cs:105`, `LoanReminderTests.cs:86`, `BorrowLimitTests.cs:91`, `BorrowLimitTests.cs:148`.
  `BookArchiveTests.cs:181` (return after archive): flag, then accept as admin; assert accept is 200 and stock 1.
  `LoanExtensionTests.Return_racing_with_an_extension_still_succeeds_once` (line ~125): flag first (outside the race), then register `BeforeNextSave` and race the **admin accept** instead; same assertions.
  `LoanEndpointTests.Return_someone_elses_loan_returns_404`: unchanged.

- [ ] **Step 8: Run the whole suite**
  Run: `dotnet test`
  Expected: all PASS.

---

### Task 2: Admin rejects; emails on accept and reject

**Files:**
- Modify: `BookshopApp.Services/Email/INotifications.cs`, `BookshopApp.Services/Email/Notifications.cs`
- Modify: `BookshopApp.Services/Interfaces/ILoanService.cs`, `BookshopApp.Services/LoanService.cs` (inject `INotifications`; check the DI registration still resolves)
- Modify: `BookshopApp.Api/Controllers/LoansController.cs`
- Test: `BookshopApp.Api.Tests/LoanEndpointTests.cs`, `BookshopApp.Api.Tests/NotificationTests.cs`

**Interfaces:**
- Consumes: Task 1's `FindAsync`, `AcceptReturnAsync`, `ApiFactory.ReturnLoanAsync`.
- Produces:
  - `void INotifications.ReturnAccepted(Loan loan)`, `void INotifications.ReturnRejected(Loan loan)` (loan with `Request.User` and `Request.Book` loaded).
  - `Task<LoanModel> ILoanService.RejectReturnAsync(int loanId)`
  - `POST /api/loans/{id}/reject-return` (Admin)

- [ ] **Step 1: Write the failing tests**
  - `LoanEndpointTests.Reject_return_clears_pending_and_keeps_stock`: flag, admin rejects → 200, `ReturnRequestedAt == null`, `ReturnedAt == null`, stock 0.
  - `LoanEndpointTests.Reject_unflagged_loan_returns_409`.
  - `LoanEndpointTests.Reject_as_customer_returns_403`.
  - `LoanEndpointTests.Rejected_return_can_be_flagged_again`: flag, reject, flag → 200 with `ReturnRequestedAt` set.
  - `NotificationTests.Accepting_a_return_emails_the_customer`: single email to `ana@example.com`, subject contains `"return"` and `"Dune"`, body contains `"Dune"`.
  - `NotificationTests.Rejecting_a_return_emails_the_customer_with_the_due_date`: subject contains `"Dune"`; body contains `"received"` and the formatted due date (`"15 December 2026"` for a loan borrowed at the factory's start time).
  - `NotificationTests.Flagging_a_return_sends_nothing`: after the customer flags, no email to `ana@example.com` beyond the borrow approval one.

- [ ] **Step 2: Run to verify they fail**
  Run: `dotnet test BookshopApp.Api.Tests --filter "FullyQualifiedName~LoanEndpointTests|FullyQualifiedName~NotificationTests"`
  Expected: new tests FAIL.

- [ ] **Step 3: Implement the emails** in `Notifications`, following the `LoanDueSoon` style:
  - `ReturnAccepted`: subject `"{title} return confirmed"`; body says the book is back and the loan is closed.
  - `ReturnRejected`: subject `"{title} return not received"`; body says we haven't received it, the loan is still open, and it's due back on `Date(loan.DueAt)`; ask them to contact the shop if they believe this is wrong.

- [ ] **Step 4: Implement `RejectReturnAsync`** — same two 409 checks as accept; set `ReturnRequestedAt = null`; save with `DbUpdateConcurrencyException` → 409; then `notifications.ReturnRejected(loan)`. In `AcceptReturnAsync`, call `notifications.ReturnAccepted(loan)` after the stock save. Add the endpoint.

- [ ] **Step 5: Fix the one test the accept email breaks** — `LoanReminderTests.Returned_loan_sends_nothing` asserts `Emails.Sent` is empty; add `_factory.Emails.Clear()` after `ReturnLoanAsync`.

- [ ] **Step 6: Run the whole suite** — `dotnet test`, expected all PASS.

---

### Task 3: Rules while a return is pending

**Files:**
- Modify: `BookshopApp.Services/LoanService.cs` (`IsOverdue`, `ToModel.CanExtend`, `ExtendAsync`, `GetActiveAsync`)
- Modify: `BookshopApp.Services/Interfaces/ILoanService.cs`, `BookshopApp.Api/Controllers/LoansController.cs` (`Active` gets `[FromQuery] bool returnPending = false`)
- Modify: `BookshopApp.Services/RequestService.cs` (`EnsureCanBorrowAsync` overdue check)
- Modify: `BookshopApp.Services/StatsService.cs` (overdue count, line ~56)
- Modify: `BookshopApp.Services/LoanReminderService.cs` (add `l.ReturnRequestedAt == null` to the query)
- Test: `LoanEndpointTests.cs`, `LoanExtensionTests.cs`, `BorrowLimitTests.cs`, `LoanReminderTests.cs`, `DashboardTests.cs`

**Interfaces:**
- Consumes: Tasks 1–2 endpoints and `ApiFactory.ReturnLoanAsync`.
- Produces: `Task<IReadOnlyList<LoanModel>> ILoanService.GetActiveAsync(bool overdueOnly, bool returnPendingOnly)`; `GET /api/loans?returnPending=true`, ordered by `ReturnRequestedAt`, then `Id`. Both filters combine with AND.

- [ ] **Step 1: Write the failing tests**
  - `LoanEndpointTests.Pending_list_shows_only_flagged_loans_oldest_first`: three loans; flag #2 then #1 a day later; `?returnPending=true` → `[#2, #1]`.
  - `LoanEndpointTests.Flagged_on_time_is_not_overdue_while_waiting`: flag on day 10, advance to day 20 → `IsOverdue == false` in `/mine`; `?overdue=true` is empty.
  - `BorrowLimitTests.Flagging_late_stays_overdue_until_accepted`: advance 15 days, flag → a new borrow request is 409; admin accepts → 201.
  - `BorrowLimitTests.Flagged_on_time_does_not_block_borrowing`: flag on day 10, advance to day 20, new borrow request → 201.
  - `BorrowLimitTests.Pending_return_still_counts_toward_limit`: 3 loans, flag one, a fourth borrow request → 409.
  - `LoanEndpointTests.Rejected_after_due_date_is_overdue_again`: flag on day 10, advance to day 20, admin rejects → `IsOverdue == true`.
  - `LoanExtensionTests.Pending_return_cannot_be_extended`: flag → extend 409; `/mine` shows `CanExtend == false`.
  - `LoanReminderTests.Pending_return_sends_nothing`: flag, move to day 16, run reminders → no emails to the customer.
  - `DashboardTests.Overdue_count_ignores_returns_flagged_on_time`: one loan flagged on time, one not flagged; at day 20 the overdue count is 1.

- [ ] **Step 2: Run to verify they fail** — `dotnet test`; expected: the new tests FAIL, existing ones PASS.

- [ ] **Step 3: Apply the overdue rule** in `LoanService.IsOverdue`, the `GetActiveAsync` overdue filter, `RequestService.EnsureCanBorrowAsync` and `StatsService` (EF translates `??` to `COALESCE`). In `ExtendAsync`, after the "already returned" check, 409 `"This return is waiting for confirmation; it can't be extended"` when `ReturnRequestedAt != null`. `CanExtend` also requires `ReturnRequestedAt == null`. Add the `returnPendingOnly` filter and ordering. Skip pending loans in `LoanReminderService`.

- [ ] **Step 4: Run the whole suite** — `dotnet test`; expected all PASS.
