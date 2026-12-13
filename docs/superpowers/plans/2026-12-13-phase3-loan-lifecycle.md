# Phase 3: loan lifecycle — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Loan extension, borrow limits (3 active, none while overdue), and history filters.

**Architecture:** Rules live in `LoanService` / `RequestService`; `Loan` gains `ExtendedAt` and an `xmin` `Version`. Controllers only add a route and query filters.

**Tech Stack:** .NET 10, EF Core 10 (Npgsql; InMemory in tests), xUnit, FakeTimeProvider.

**Spec:** `docs/superpowers/specs/2026-12-13-phase3-loan-lifecycle-design.md`

## Global Constraints

- Additive API only; omitted filters = today's behaviour. The user commits and applies migrations.
- `Loan.MaxActiveLoans = 3`, `Loan.ExtensionDays = 14`. Overdue = `now > DueAt`.

## Review Focus

- Extending exactly at the due instant (`now == DueAt`) → allowed (not overdue yet) (Task 1 test).
- Returned loans never count toward the limit or the overdue block (Task 2 test).
- Buy requests ignore both borrow rules (Task 2 test).
- A cancelled/rejected borrow request frees its slot (Task 2 test).
- Concurrent extend (Version bumped before save) → 409, due date moved once (Task 1 test).

---

### Task 1: Extension
**Files:** `Loan.cs` (+`ExtendedAt`, `Version`, constants), `LoanConfiguration.cs` (`Version` IsRowVersion), `LoanModel` (+`ExtendedAt`, `CanExtend`), `ILoanService`/`LoanService` (`Task<LoanModel> ExtendAsync(int userId, int loanId)`), `LoansController` (`POST {id:int}/extend`); tests `LoanExtensionTests.cs`, `LoanModelTests.cs` (xmin).
- [ ] Tests: extend moves due +14 and sets `extendedAt`, `canExtend` false after; second extend 409; overdue 409; at due instant OK; returned 409; other user's 404; concurrent change 409 with due moved once; `canExtend` true on a fresh loan.
- [ ] Implement; catch `DbUpdateConcurrencyException` → `ConflictException`.

### Task 2: Borrow rules
**Files:** `RequestService` (create + approve recheck); tests `BorrowLimitTests.cs`.
- [ ] Tests: 3 active → 4th request 409; 2 active + 1 pending → 409; cancelled/rejected pending frees slot; returned loan frees slot; Buy allowed at limit and while overdue; overdue active loan → borrow 409; approve with 3 active (request made earlier) → 409 and stock unchanged; approve while requester overdue → 409.
- [ ] Implement private `EnsureCanBorrowAsync(int userId, int? excludingRequestId, bool countPending)`.

### Task 3: History filters
**Files:** `ILoanService.GetForUserAsync(int userId, LoanStatusFilter? status)`, `IRequestService.GetForUserAsync(int userId, RequestType? type, RequestStatus? status)`, `enum LoanStatusFilter { Active, Returned }` in Services.Models, controllers; tests `HistoryTests.cs`.
- [ ] Tests: loans `status=active` / `returned` / none; requests `type=Buy&status=Approved` shows purchase with price; `status=bogus` → 400.
- [ ] Implement.

### Task 4: Migration + full run
- [ ] `dotnet ef migrations add AddLoanExtension ...`; check it adds only `ExtendedAt` (+ xmin no-op).
- [ ] `dotnet test` green.
