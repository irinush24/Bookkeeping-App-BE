# Books, Requests and Loans Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Endpoints for books, borrow/buy requests with admin approval, and loans with returns, keeping stock correct.

**Architecture:** One service per area in `BookshopApp.Services` (`BookService`, `RequestService`, `LoanService`) over `BookshopDbContext`, returning record models. Thin controllers in `BookshopApp.Api` read the user id from the cookie claims. Services throw `NotFoundException`/`ConflictException`, mapped to 404/409 ProblemDetails by one exception handler. Tests are HTTP integration tests in `BookshopApp.Api.Tests` (InMemory DB, fake Google, `FakeTimeProvider`).

**Tech Stack:** ASP.NET Core 10 controllers, EF Core 10, xUnit, `Microsoft.Extensions.TimeProvider.Testing` 10.x.

**Spec:** `docs/superpowers/specs/2026-12-02-books-requests-loans-design.md`

## Global Constraints

- Every endpoint requires sign-in (`[Authorize]`); admin endpoints `[Authorize(Roles = "Admin")]`.
- Unsafe requests in tests send `X-Requested-With` (existing `ApiFactory.CreateHttpsClient()` does).
- Loan period `Loan.DefaultLoanDays` (14). All times UTC from `TimeProvider`.
- Errors: 400 validation, 404 not found / not yours, 409 rule broken.
- No commits unless the user asks.

## Review Focus

1. Two admins approve the last copy at the same moment → one succeeds, the other gets 409 (xmin + CHECK; InMemory cannot reproduce the race — Task 3 tests the sequential case, review checks the retry code).
2. Customer cancels/returns someone else's request/loan → 404 (Tasks 2, 4).
3. Approving or rejecting an already-decided request → 409, stock unchanged (Task 3).
4. Returning the same loan twice → 409, stock +1 only once (Task 4).
5. Customer calls an admin endpoint → 403 (Tasks 1, 3, 4).

---

### Task 1: Shared plumbing and Books

**Files:**
- Create: `BookshopApp.Services/Exceptions/NotFoundException.cs`, `ConflictException.cs`
- Create: `BookshopApp.Services/Models/BookModel.cs`, `Models/BookInput.cs`, `Interfaces/IBookService.cs`, `BookService.cs`
- Create: `BookshopApp.Api/Auth/ClaimsPrincipalExtensions.cs` (`int GetUserId(this ClaimsPrincipal)`)
- Create: `BookshopApp.Api/ErrorHandling/ServiceExceptionHandler.cs` (`IExceptionHandler`: NotFound→404, Conflict→409 ProblemDetails with the message as `detail`)
- Create: `BookshopApp.Api/ApiModels/RestockRequest.cs`, `Controllers/BooksController.cs`
- Modify: `BookshopApp.Api/Program.cs` (register services, `TimeProvider.System`, `AddProblemDetails`, `AddExceptionHandler<ServiceExceptionHandler>`, `UseExceptionHandler()`)
- Modify: `BookshopApp.Api.Tests/ApiFactory.cs` (`FakeTimeProvider Time` registered as `TimeProvider`; `Task<HttpClient> SignedInClientAsync(string googleId, bool admin = false)`; `Task<int> AddBookAsync(string title = "Dune", int stock = 1, decimal price = 10m)`)
- Test: `BookshopApp.Api.Tests/BookEndpointTests.cs`

**Interfaces:**
- Produces:
  - `record BookModel(int Id, string Title, string Author, string? Isbn, string? Description, string? CoverUrl, decimal Price, int Stock)`
  - `record BookInput(string Title, string Author, string? Isbn, string? Description, string? CoverUrl, decimal Price, int Stock)` with DataAnnotations: `[Required, MaxLength(200)]` Title/Author, `[Range(0, 100000)]` Price, `[Range(0, 100000)]` Stock
  - `IBookService`: `Task<IReadOnlyList<BookModel>> SearchAsync(string? search)`, `Task<BookModel> GetAsync(int id)`, `Task<BookModel> CreateAsync(BookInput input)`, `Task<BookModel> UpdateAsync(int id, BookInput input)` (Stock ignored on update), `Task<BookModel> RestockAsync(int id, int quantity)`
  - `class NotFoundException(string message) : Exception`, `class ConflictException(string message) : Exception`
  - `record RestockRequest([Range(1, 1000)] int Quantity)`

- [ ] **Step 1: Write failing tests:** `Anonymous_cannot_list_books` (401); `Customer_can_list_and_search_books` (search "dun" finds "Dune", not "Emma"); `Get_unknown_book_returns_404`; `Customer_cannot_create_book` (403); `Admin_creates_and_updates_book` (201 then 200, update keeps Stock); `Create_book_with_missing_title_returns_400`; `Duplicate_isbn_returns_409`; `Admin_restock_adds_to_stock` (stock 1 + 5 → 6); `Restock_quantity_zero_returns_400`.
- [ ] **Step 2: Run** `dotnet test BookshopApp.Api.Tests -nodeReuse:false` — Expected: build FAIL.
- [ ] **Step 3: Implement** per Interfaces. Search: `ToLower().Contains` on Title/Author (works on Npgsql and InMemory). Duplicate ISBN checked with a query before save. Restock uses the shared stock helper `IBookService.ChangeStockAsync(int bookId, int delta)` (add it to the interface; reloads the book, throws `ConflictException("Out of stock")` if the result < 0, retries `DbUpdateConcurrencyException` up to 3 times) — Tasks 3/4 reuse it.
- [ ] **Step 4: Run** — Expected: all PASS.

### Task 2: Customer requests

**Files:**
- Create: `BookshopApp.Services/Models/RequestModel.cs`, `Interfaces/IRequestService.cs`, `RequestService.cs`
- Create: `BookshopApp.Api/ApiModels/CreateRequestRequest.cs`, `Controllers/RequestsController.cs`
- Test: `BookshopApp.Api.Tests/RequestEndpointTests.cs`

**Interfaces:**
- Consumes: `NotFoundException`, `ConflictException`, `GetUserId`, factory helpers (Task 1).
- Produces:
  - `record RequestModel(int Id, int BookId, string BookTitle, int UserId, string UserName, string Type, string Status, DateTime RequestedAt, DateTime? DecidedAt, decimal? PurchasePrice, int? LoanId)`
  - `IRequestService`: `Task<RequestModel> CreateAsync(int userId, int bookId, RequestType type)`, `Task<IReadOnlyList<RequestModel>> GetForUserAsync(int userId)`, `Task<RequestModel> CancelAsync(int userId, int requestId)`
  - `record CreateRequestRequest([Required] int? BookId, [Required] RequestType? Type)` — JSON enum as string (`JsonStringEnumConverter` added in Program.cs).

- [ ] **Step 1: Write failing tests:** `Customer_creates_borrow_request` (201, Status "Pending", RequestedAt = fake now); `Request_for_unknown_book_returns_404`; `Request_when_out_of_stock_returns_409`; `Second_pending_request_for_same_book_returns_409`; `Mine_lists_only_own_requests`; `Cancel_pending_request` (Status "Cancelled"); `Cancel_twice_returns_409`; `Cancel_someone_elses_request_returns_404`.
- [ ] **Step 2: Run** — Expected: build FAIL.
- [ ] **Step 3: Implement.** Requests are newest first in `mine`. The duplicate rule also checks `Loans` for an active loan (`ReturnedAt == null`) of the same book by the same user; its test lives in Task 4.
- [ ] **Step 4: Run** — Expected: all PASS.

### Task 3: Admin queue, approve, reject

**Files:**
- Modify: `IRequestService.cs`, `RequestService.cs`, `RequestsController.cs`
- Test: `BookshopApp.Api.Tests/RequestApprovalTests.cs`

**Interfaces:**
- Consumes: `IBookService.ChangeStockAsync(int bookId, int delta)` (Task 1), `TimeProvider`.
- Produces: `Task<IReadOnlyList<RequestModel>> GetByStatusAsync(RequestStatus status)` (oldest first), `Task<RequestModel> ApproveAsync(int adminId, int requestId)`, `Task<RequestModel> RejectAsync(int adminId, int requestId)`.

- [ ] **Step 1: Write failing tests:** `Customer_cannot_see_queue` (403); `Queue_lists_pending_oldest_first`; `Approve_borrow_creates_loan_due_in_14_days_and_lowers_stock` (DueAt = now + 14d, LoanId set, stock −1, DecidedAt, DecidedBy admin); `Approve_buy_saves_purchase_price`; `Approve_last_copy_twice_returns_409` (two pending requests from two customers, stock 1 → first 200, second 409, stock 0, second still Pending); `Approve_already_decided_returns_409` (stock unchanged); `Reject_sets_status_and_keeps_stock`.
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement.** Approve: load request (404), must be Pending (409), `ChangeStockAsync(bookId, -1)`, then set status/decision/loan or price and save.
- [ ] **Step 4: Run** — Expected: all PASS.

### Task 4: Loans

**Files:**
- Create: `BookshopApp.Services/Models/LoanModel.cs`, `Interfaces/ILoanService.cs`, `LoanService.cs`, `BookshopApp.Api/Controllers/LoansController.cs`
- Test: `BookshopApp.Api.Tests/LoanEndpointTests.cs`

**Interfaces:**
- Consumes: `IBookService.ChangeStockAsync`, `TimeProvider`, approve flow from Task 3.
- Produces:
  - `record LoanModel(int Id, int RequestId, int BookId, string BookTitle, int UserId, string UserName, DateTime BorrowedAt, DateTime DueAt, DateTime? ReturnedAt, bool IsOverdue)` — `IsOverdue` = not returned and now > DueAt.
  - `ILoanService`: `Task<IReadOnlyList<LoanModel>> GetForUserAsync(int userId)`, `Task<LoanModel> ReturnAsync(int userId, int loanId)`, `Task<IReadOnlyList<LoanModel>> GetActiveAsync(bool overdueOnly)`.

- [ ] **Step 1: Write failing tests:** `Mine_lists_own_loans`; `Return_sets_returned_at_and_restores_stock`; `Return_twice_returns_409` (stock +1 once); `Return_someone_elses_loan_returns_404`; `Overdue_lists_only_loans_past_due` (advance `FakeTimeProvider` 15 days); `Customer_cannot_list_all_loans` (403); `Active_loan_blocks_new_request_for_same_book` (409, from spec rule).
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement.** Return: load loan with request (404 if not the user's), `ReturnedAt` must be null (409), set `ReturnedAt`, `ChangeStockAsync(bookId, +1)`, save.
- [ ] **Step 4: Run** `dotnet test "Bookshop App BE.slnx" -nodeReuse:false` — Expected: all PASS; `dotnet build` 0 warnings.
