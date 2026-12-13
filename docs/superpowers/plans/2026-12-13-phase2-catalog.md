# Phase 2: catalog — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Paged/sorted book list, archiving, and a genres catalog with a many-to-many link to books.

**Architecture:** Entities + configurations in Repository (one migration), rules in Services (`BookService`, new `GenreService`), thin controllers. Visibility of archived books is decided by an `isAdmin` flag the controller passes in.

**Tech Stack:** .NET 10, EF Core 10 (Npgsql; InMemory for tests), xUnit.

**Spec:** `docs/superpowers/specs/2026-12-13-phase2-catalog-design.md`

## Global Constraints

- No change to `/api/auth/*` or `UserModel` (frontend depends on them).
- The user commits; no commit steps. The user applies the migration.
- Sort values exactly: `title`, `author`, `price`, `price_desc`, `newest`. `pageSize` 1–100, default 20. Max 5 genres per book. Genre Name max 50, Slug max 60, Description max 500.

## Review Focus

- Customer passing `includeArchived=true` → still no archived books (Task 2 test).
- Request created before archive, approved after → 409, stock unchanged (Task 2 test).
- Renaming a genre to another's name in different case → 409 (Task 3 test).
- Update book with the same genres again → no duplicate-key error (Task 3 test).
- Genre name made only of symbols (slug would be empty) → 400 (Task 3 test).

---

### Task 1: Paging and sorting

**Files:** Create `Services/Models/BookSearch.cs`, `Services/Models/PagedResult.cs`; modify `IBookService`, `BookService`, `BooksController`; test `BookEndpointTests.cs` (update list tests to read `items`), new `BookListTests.cs`.

**Interfaces — Produces:**
- `class BookSearch { string? Search; string? Genre; bool IncludeArchived; [Range(1, int.MaxValue)] int Page = 1; [Range(1,100)] int PageSize = 20; [RegularExpression(sort values)] string Sort = "title"; }` bound with `[FromQuery]`.
- `record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount) { int TotalPages }`.
- `Task<PagedResult<BookModel>> SearchAsync(BookSearch search, bool isAdmin)`.

- [ ] Tests: default page has `page=1,pageSize=20,totalCount`; 25 books → page 2 of size 10 has 10 items, `totalPages=3`; page past end → empty items 200; each sort orders correctly (ties by Id); `pageSize=101`, `page=0`, `sort=rating` → 400.
- [ ] Implement; run tests green.

### Task 2: Archiving

**Files:** modify `Book.cs`, `BookConfiguration.cs` (default false), `BookModel` (+`IsArchived`), `BookService`, `RequestService` (create + approve recheck), `BooksController`; test `BookArchiveTests.cs`.

**Interfaces — Produces:** `Task<BookModel> ArchiveAsync(int adminId, int bookId)`, `Task<BookModel> UnarchiveAsync(int bookId)`, `Task<BookModel> GetAsync(int id, bool isAdmin)`.

- [ ] Tests: customer list hides archived even with `includeArchived=true`; admin sees with flag; customer `GET {id}` 404, admin 200; request archived → 409; archive rejects pending (status Rejected, decided by admin), approved/active loan untouched; return of an archived book adds stock; approve after archive → 409 and stock unchanged; unarchive makes it visible; customer archive → 403.
- [ ] Implement (archive retries up to 3 times on concurrency conflict, clearing the change tracker each attempt); run green.

### Task 3: Genres

**Files:** create `Entities/Genre.cs`, `Entities/BookGenre.cs`, `Configurations/GenreConfiguration.cs`, `Configurations/BookGenreConfiguration.cs`, `Services/GenreService.cs`, `Interfaces/IGenreService.cs`, `Models/GenreModel.cs`, `Models/GenreInput.cs`, `Exceptions/ValidationException.cs`, `Controllers/GenresController.cs`; modify `Book.cs`, `BookshopDbContext`, `BookInput` (+`int[]? GenreIds = null`, `[MaxLength(5)]`), `BookModel` (+`Genres`), `BookService` (includes, filter, set genres), `ServiceExceptionHandler` (400), `SampleData`, `Program.cs`; tests `Repository.Tests/GenreModelTests.cs`, `GenreEndpointTests.cs`, `BookGenreTests.cs`, extend `SampleDataTests`.

**Interfaces — Produces:**
- `record GenreModel(int Id, string Name, string Slug, string? Description, int BookCount)`; `record BookGenreModel(int Id, string Name, string Slug)`.
- `record GenreInput([Required, MaxLength(50)] string Name, [MaxLength(500)] string? Description)`.
- `IGenreService`: `ListAsync()`, `GetAsync(string slug)`, `CreateAsync(GenreInput)`, `UpdateAsync(int id, GenreInput)`, `DeleteAsync(int id)`; `static string Genre.ToSlug(string name)`.

- [ ] Model tests: `Genres` table has unique index on `Slug`; Name max 50 required; Slug max 60 required; Description max 500; `BookGenre` composite key (BookId, GenreId); Book→BookGenre cascade, Genre→BookGenre restrict; CreatedAt/UpdatedAt default `now()`.
- [ ] Endpoint tests: list ordered by name with `bookCount` excluding archived; get by slug / 404; admin create → 201 with slug `science-fiction` from "Science Fiction"; duplicate name in other case → 409; rename regenerates slug; delete unused → 204, in use → 409; customer create → 403; symbols-only name → 400.
- [ ] Book tests: create with genreIds → `genres` sorted by name; unknown id → 400; 6 ids → 400; duplicates ignored; update replaces genres and re-saving same set works; `?genre=slug` filters.
- [ ] Sample data: 6 genres, every sample book has ≥1.
- [ ] Implement; run green.

### Task 4: Migration and full run

- [ ] `dotnet ef migrations add AddGenresAndArchiving --project BookshopApp.Repository --startup-project BookshopApp.Api`; inspect the generated SQL operations match the model tests.
- [ ] `dotnet test` → all green.
