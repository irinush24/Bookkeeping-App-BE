# Database Schema Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add an EF Core + PostgreSQL (Neon) data layer with Users, Books, Requests and Loans, and create them in Neon with an `InitialCreate` migration.

**Architecture:** Entities, enums, `BookshopDbContext` and one `IEntityTypeConfiguration<T>` per entity live in `BookshopApp.Repository`. A `AddBookshopDatabase` extension registers the context from `ConnectionStrings:BookshopDb`; `Program.cs` calls it. Model rules are pinned by tests that inspect `context.Model` (no database needed).

**Tech Stack:** .NET 10, EF Core 10, `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4, `Microsoft.EntityFrameworkCore.Design` 10.0.15, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-02-database-schema-design.md`

## Global Constraints

- Target `net10.0`; EF Core packages stay on 10.0.x (11.x needs .NET 11).
- Connection string key: `ConnectionStrings:BookshopDb`. Never write it to any file in the repo.
- All ids `int` identity. Timestamps `DateTime` (UTC) → `timestamptz`. Enums stored as strings.
- All foreign keys `DeleteBehavior.Restrict`.
- Migrations use the direct (non-pooler) Neon host (already what the user secret holds).
- No commits unless the user asks.

## Review Focus

1. Two admins approve the last copy at the same moment → second save must fail, not drive stock to -1 (Books `xmin` concurrency token + `Stock >= 0` check; tests in Task 1).
2. Same Google account signs in twice → no duplicate user (unique `GoogleId`, `Email`; test in Task 1).
3. API started in the cloud without the env var → clear startup error naming `ConnectionStrings:BookshopDb` (test in Task 3).
4. Admin deletes a book or user that has requests → refused, history kept (Restrict tests in Task 2).
5. A request gets two loans → refused (unique `Loans.RequestId`; test in Task 2).

---

### Task 1: Repository setup, test project, Users and Books

**Files:**
- Modify: `BookshopApp.Repository/BookshopApp.Repository.csproj` (add `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4)
- Create: `BookshopApp.Repository/Entities/UserRole.cs`, `Entities/User.cs`, `Entities/Book.cs`
- Create: `BookshopApp.Repository/Configurations/UserConfiguration.cs`, `Configurations/BookConfiguration.cs`
- Create: `BookshopApp.Repository/BookshopDbContext.cs`
- Create: `BookshopApp.Repository.Tests/` (`dotnet new xunit`, reference Repository, add to `Bookshop App BE.slnx`)
- Test: `BookshopApp.Repository.Tests/ModelTestHelper.cs`, `UserModelTests.cs`, `BookModelTests.cs`

**Interfaces:**
- Produces:
  - `namespace BookshopApp.Repository.Entities`: `enum UserRole { Customer, Admin }`
  - `class User { int Id; string GoogleId; string Email; string Name; string? PictureUrl; UserRole Role; DateTime CreatedAt; ICollection<Request> Requests }` (add `Requests` in Task 2)
  - `class Book { int Id; string Title; string Author; string? Isbn; string? Description; string? CoverUrl; decimal Price; int Stock; uint Version; DateTime CreatedAt; ICollection<Request> Requests }` (add `Requests` in Task 2)
  - `namespace BookshopApp.Repository`: `class BookshopDbContext(DbContextOptions<BookshopDbContext> options) : DbContext` with `DbSet<User> Users`, `DbSet<Book> Books`; `OnModelCreating` calls `ApplyConfigurationsFromAssembly`; `ConfigureConventions` stores every enum as string.
  - Test helper: `static IModel ModelTestHelper.BuildModel()` — `new BookshopDbContext(new DbContextOptionsBuilder<BookshopDbContext>().UseNpgsql("Host=localhost").Options).Model` (no connection is opened).

- [ ] **Step 1: Write failing tests** in `UserModelTests` / `BookModelTests`:
  - `User_GoogleId_and_Email_have_unique_indexes` — the entity has unique indexes on exactly `[GoogleId]` and `[Email]`.
  - `User_Role_is_stored_as_string_and_defaults_to_Customer` — `GetProviderClrType() == typeof(string)`, default value `UserRole.Customer`.
  - `CreatedAt_defaults_to_now` — on both `User` and `Book`, `GetDefaultValueSql() == "now()"`.
  - `Book_Price_is_numeric_10_2` — `GetColumnType() == "numeric(10,2)"`.
  - `Book_Stock_has_non_negative_check` — a check constraint named `CK_Books_Stock_NonNegative` with SQL `"Stock" >= 0`.
  - `Book_Version_is_xmin_concurrency_token` — `IsConcurrencyToken`, column name `xmin`.
  - `Book_Isbn_is_unique` — unique index on `[Isbn]`.
  - `Required_text_columns_are_required` — `User.GoogleId/Email/Name`, `Book.Title/Author` are not nullable.

- [ ] **Step 2: Run** `dotnet test BookshopApp.Repository.Tests` — Expected: build FAIL (types not defined).

- [ ] **Step 3: Implement** entities, configurations and `BookshopDbContext` per the Interfaces block. `Version` uses `.IsRowVersion()` (Npgsql maps `uint` row version to `xmin`). Check constraint via `ToTable(t => t.HasCheckConstraint(...))`.

- [ ] **Step 4: Run** `dotnet test BookshopApp.Repository.Tests` — Expected: all PASS.

### Task 2: Requests and Loans

**Files:**
- Create: `BookshopApp.Repository/Entities/RequestType.cs`, `RequestStatus.cs`, `Request.cs`, `Loan.cs`
- Create: `BookshopApp.Repository/Configurations/RequestConfiguration.cs`, `LoanConfiguration.cs`
- Modify: `Entities/User.cs`, `Entities/Book.cs` (add `Requests` navigation), `BookshopDbContext.cs` (add `DbSet<Request> Requests`, `DbSet<Loan> Loans`)
- Test: `BookshopApp.Repository.Tests/RequestModelTests.cs`, `LoanModelTests.cs`

**Interfaces:**
- Consumes: `User`, `Book`, `BookshopDbContext`, `ModelTestHelper.BuildModel()` from Task 1.
- Produces:
  - `enum RequestType { Borrow, Buy }`, `enum RequestStatus { Pending, Approved, Rejected, Cancelled }`
  - `class Request { int Id; int UserId; User User; int BookId; Book Book; RequestType Type; RequestStatus Status; DateTime RequestedAt; DateTime? DecidedAt; int? DecidedByUserId; User? DecidedBy; decimal? PurchasePrice; Loan? Loan }`
  - `class Loan { int Id; int RequestId; Request Request; DateTime BorrowedAt; DateTime DueAt; DateTime? ReturnedAt }`
  - `public const int Loan.DefaultLoanDays = 14;` (used by the future approval service)

- [ ] **Step 1: Write failing tests:**
  - `Request_has_two_foreign_keys_to_Users` — FKs on `UserId` (required) and `DecidedByUserId` (optional), both principal `User`.
  - `Request_Status_defaults_to_Pending_and_enums_are_strings` — default `RequestStatus.Pending`; `Type` and `Status` provider type `string`.
  - `Request_RequestedAt_defaults_to_now` — `GetDefaultValueSql() == "now()"`.
  - `Request_PurchasePrice_is_nullable_numeric_10_2`.
  - `Loan_RequestId_is_unique` — unique index on `[RequestId]`; FK principal `Request`, required.
  - `All_foreign_keys_restrict_delete` — every FK in the model has `DeleteBehavior.Restrict`.
  - `Loan_default_period_is_14_days` — `Loan.DefaultLoanDays == 14`.

- [ ] **Step 2: Run** `dotnet test BookshopApp.Repository.Tests` — Expected: build FAIL.

- [ ] **Step 3: Implement** entities and configurations. `Request.User` ↔ `User.Requests`; `Request.DecidedBy` has no inverse navigation. `Loan` ↔ `Request.Loan` one-to-one with FK on `Loan`.

- [ ] **Step 4: Run** `dotnet test BookshopApp.Repository.Tests` — Expected: all PASS.

### Task 3: Register the database in the API

**Files:**
- Create: `BookshopApp.Repository/DependencyInjection.cs`
- Modify: `BookshopApp.Api/Program.cs` (call `builder.Services.AddBookshopDatabase(builder.Configuration);` after `AddControllers`)
- Modify: `BookshopApp.Api/BookshopApp.Api.csproj` (add `Microsoft.EntityFrameworkCore.Design` 10.0.15 with `PrivateAssets=all`)
- Test: `BookshopApp.Repository.Tests/DependencyInjectionTests.cs` (add `Microsoft.Extensions.Configuration` 10.0.15 to the test project for `ConfigurationBuilder.AddInMemoryCollection`)

**Interfaces:**
- Consumes: `BookshopDbContext` from Task 1.
- Produces: `namespace BookshopApp.Repository`: `public static IServiceCollection AddBookshopDatabase(this IServiceCollection services, IConfiguration configuration)`.

- [ ] **Step 1: Write failing tests:**
  - `Registers_BookshopDbContext_using_Npgsql` — with in-memory config `ConnectionStrings:BookshopDb = "Host=localhost;Database=test"`, resolving `BookshopDbContext` from a scope succeeds and `Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL"`.
  - `Throws_when_connection_string_missing` — empty config → `InvalidOperationException` whose message contains `ConnectionStrings:BookshopDb`, thrown by `AddBookshopDatabase` itself.

- [ ] **Step 2: Run** `dotnet test BookshopApp.Repository.Tests` — Expected: build FAIL.

- [ ] **Step 3: Implement** `AddBookshopDatabase` (read `GetConnectionString("BookshopDb")`, throw if null/blank, `AddDbContext<BookshopDbContext>(o => o.UseNpgsql(cs))`) and wire it into `Program.cs`.

- [ ] **Step 4: Run** `dotnet test BookshopApp.Repository.Tests` then `dotnet build` — Expected: tests PASS, solution builds with 0 errors.

### Task 4: InitialCreate migration applied to Neon

**Files:**
- Create: `BookshopApp.Repository/Migrations/*_InitialCreate.cs` (generated) and model snapshot

- [ ] **Step 1: Install tool** `dotnet tool install --global dotnet-ef --version 10.0.15` (skip if `dotnet ef --version` already prints 10.x).

- [ ] **Step 2: Generate** `dotnet ef migrations add InitialCreate --project BookshopApp.Repository --startup-project BookshopApp.Api` — Expected: "Done."; generated file creates tables `Users`, `Books`, `Requests`, `Loans` with the check constraint and unique indexes, and no `xmin` column is created (it is a system column).

- [ ] **Step 3: Check model and migration agree** `dotnet ef migrations has-pending-model-changes --project BookshopApp.Repository --startup-project BookshopApp.Api` — Expected: "No changes have been made to the model since the last migration."

- [ ] **Step 4: Apply to Neon** `dotnet ef database update --project BookshopApp.Repository --startup-project BookshopApp.Api` — Expected: "Done."

- [ ] **Step 5: Verify** `dotnet ef migrations list --project BookshopApp.Repository --startup-project BookshopApp.Api` — Expected: `..._InitialCreate` listed without "(Pending)".
