# Database schema design

Date: 2026-12-02

## Intent

Give the Bookshop app a cloud database so customers can borrow and buy books and
admins can approve requests and restock. Personal project: keep it simple, but
model borrowing the "real world" way (a request is separate from the loan it
produces).

## Goals

- PostgreSQL on Neon (project `BookShopApp`, branch `production`, Frankfurt),
  accessed with EF Core + Npgsql, code-first with migrations.
- Tables for users, books, requests and loans, created by an `InitialCreate`
  migration applied to Neon.

## Non-goals

- Payments, fines, price history, refunds of purchases.
- API endpoints and services for books/requests/loans (next piece of work).
- Saving the user on Google sign-in (`/api/auth/verify`) — next piece of work.

## Constraints

- .NET 10; data code lives in `BookshopApp.Repository` (already referenced by
  `BookshopApp.Services`).
- Connection string read from `ConnectionStrings:BookshopDb` (user secrets
  locally, env var `ConnectionStrings__BookshopDb` in the cloud). Never in git.
- Migrations use the direct (non-pooler) Neon host.

## Approaches considered

- A. One `Orders` table for borrow and buy — simplest, but mixes concepts.
- B. Separate `BorrowRequests` / `PurchaseRequests` — duplicated approval logic.
- **C. `Requests` + `Loans` (chosen by the user)** — a request (borrow or buy)
  goes through approval; an approved borrow creates a `Loan` that tracks the
  book while it is out. Cleanest model of the real world.

## Decided with the user

- Actors: Customer (Google sign-in) and Admin.
- Customers request to borrow or buy; admins approve or reject; customers
  return borrowed books. Only borrowed books can be returned.
- Admin is a role column on the user; the first admin is set by hand in the DB.
- One shared stock count per book; one copy of one book per request.
- Borrow due date stored (14 days from approval); no fines.

## Schema

All ids are `int` identity. Timestamps are `timestamptz` (UTC). Enums stored as
strings.

**Users**
- `Id`, `GoogleId` (unique), `Email` (unique), `Name`, `PictureUrl?`,
  `Role` (`Customer` | `Admin`, default `Customer`), `CreatedAt`.

**Books**
- `Id`, `Title`, `Author`, `Isbn?` (unique when set), `Description?`,
  `CoverUrl?`, `Price` (`numeric(10,2)`), `Stock` (`int`, check `>= 0`),
  `CreatedAt`.

**Requests**
- `Id`, `UserId` → Users, `BookId` → Books, `Type` (`Borrow` | `Buy`),
  `Status` (`Pending` | `Approved` | `Rejected` | `Cancelled`),
  `RequestedAt`, `DecidedAt?`, `DecidedByUserId?` → Users (the admin),
  `PurchasePrice?` (book price copied on approval of a `Buy`).

**Loans**
- `Id`, `RequestId` → Requests (unique, 1:1), `BorrowedAt`, `DueAt`,
  `ReturnedAt?`. A loan is active while `ReturnedAt` is null.

## Behaviour the schema supports

- Approve request: `Stock -= 1` (refused if 0); for `Borrow` create a `Loan`
  with `DueAt = BorrowedAt + 14 days`; for `Buy` copy `Price` into
  `PurchasePrice`.
- Return: set `Loan.ReturnedAt`, `Stock += 1`.
- Restock: `Stock += n`.
- Customer may cancel their own `Pending` request.

## Calls made by Claude (check these)

- `Cancelled` status, `DecidedByUserId` and `PurchasePrice` added — cheap and
  useful for history.
- Author kept as a text column, not a separate Authors table.
- No restock history table.
- Deleting users/books with requests is restricted (no cascade).

## Left to the builder

- Entity configuration style (`IEntityTypeConfiguration<T>` per entity).
- Guarding `Stock` against concurrent approvals (e.g. Postgres `xmin`
  concurrency token on Books).
