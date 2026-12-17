# Book Delete and Per-User History Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Admins can delete never-used books and read one user's loans, refunds and requests.

**Architecture:** One new service method and four controller actions that reuse the existing per-user queries.

**Tech Stack:** ASP.NET Core 10, EF Core 10, xUnit + WebApplicationFactory.

**Spec:** `docs/superpowers/specs/2026-12-13-book-delete-user-history-design.md`

## Global Constraints
- All new endpoints are Admin-only.
- 409 message for used books: "This book has orders or loans; archive it instead".

## Review Focus
- Book that only ever had a cancelled or rejected request → still counts as used (409).
- Deleting removes its BookGenres links; the genre itself stays.
- Customer calling any new endpoint → 403.
- Unknown user id on the history endpoints → 404, not an empty list.

---

### Task 1: Delete untouched books
**Files:** Modify `IBookService.cs`, `BookService.cs`, `BooksController.cs`; Test `BookDeleteTests.cs`
**Produces:** `IBookService.DeleteAsync(int bookId) -> Task`

- [ ] Tests (fail first): `Untouched_book_is_deleted_with_its_genre_links` (204, book and links gone, genre stays), `Book_with_any_request_is_409` (cancelled request), `Unknown_book_is_404`, `Customer_cannot_delete_403`.
- [ ] Implement; catch `DbUpdateException` from the FK and answer the same 409.
- [ ] `dotnet test --filter BookDeleteTests` → pass.

### Task 2: Per-user history for admins
**Files:** Modify `UsersController.cs`; Test `UserHistoryTests.cs`
**Consumes:** `ILoanService.GetForUserAsync(userId, LoanStatusFilter?)`, `IRefundService.GetForUserAsync(userId)`, `IRequestService.GetForUserAsync(userId, RequestType?, RequestStatus?)`, `IUserService.GetByIdAsync(id)` (null → 404).

- [ ] Tests (fail first): admin sees only that user's loans (with `status` filter), refunds, requests (with `type`/`status`); unknown user 404; customer 403.
- [ ] Implement the three actions.
- [ ] Full `dotnet test` → pass.
