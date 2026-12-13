# Phase 2: catalog — paging, archiving, genres

Date: 2026-12-13

## Intent

Make the catalog ready for a real books page: pages and sorting, retiring a
book without deleting its history, and browsing by genre.

## Constraints

- Must not break the frontend. Checked 2026-12-13: it only calls
  `/auth/verify`, `/auth/me`, `/auth/logout` and reads the user shape
  (`id, googleId, email, name, pictureUrl, role`). None of that changes.
- One migration; the user applies it to Neon with `dotnet ef database update`.

## 1. Paging and sorting

`GET /api/books?search=&genre=<slug>&includeArchived=false&page=1&pageSize=20&sort=title`

- `sort`: `title` (default), `author`, `price`, `price_desc`, `newest`;
  ties broken by `Id`.
- `page` ≥ 1, `pageSize` 1–100 (default 20). Bad values / unknown sort → 400.
- Response: `{ items, page, pageSize, totalCount, totalPages }`. A page past
  the end returns empty `items` (200).
- Unknown genre slug → empty result (it's a filter, like search).
- `search` matches title, author or any genre name (partial, ignoring case);
  `genre` is the exact slug filter for a dropdown. They combine.

## 2. Archiving

- `Book.IsArchived` (default false). `POST /api/books/{id}/archive`,
  `POST /api/books/{id}/unarchive` — Admin; idempotent; return the book.
- Customers: archived books hidden from the list, `GET /api/books/{id}` → 404,
  new request → 409 "This book is no longer available".
- Admins: list includes archived only with `includeArchived=true`
  (ignored for customers); `GET {id}` works; `isArchived` on every book.
- Approving a request for an archived book → 409 (covers a request created
  just before archiving).
- Archiving rejects that book's pending requests (`DecidedAt` = now,
  `DecidedByUserId` = acting admin).
- Active loans unaffected; returns still add stock.

## 3. Genres

`Genres`: `Id`, `Name` (required, max 50, unique ignoring case), `Slug`
(max 60, unique, generated from Name: lowercase, non-alphanumerics → `-`,
trimmed of `-`), `Description` (max 500, optional), `CreatedAt`, `UpdatedAt`.
Renaming regenerates the slug.

`BookGenres`: `BookId`, `GenreId`, composite PK, index on `GenreId`; both
foreign keys Restrict (project rule: every FK restricts; books are archived,
not deleted). Max 5 genres per book.

Endpoints (signed in):
- `GET /api/genres` — ordered by name, each with `bookCount` (non-archived books).
- `GET /api/genres/{slug}` — 404 unknown.
- `POST /api/genres`, `PUT /api/genres/{id}` — Admin; duplicate name/slug → 409.
- `DELETE /api/genres/{id}` — Admin; 409 while any book uses it; 204.

Books: `BookInput.genreIds` (optional, max 5, duplicates ignored); unknown id
→ 400. `BookModel` gains `isArchived` and `genres: [{ id, name, slug }]`.
`PUT` replaces the book's genres (omitted/null = none, like other optional fields).

Sample data: 6 genres, assigned to the 10 sample books; seeded with the books.

## Approaches

- **Explicit join entity `BookGenre` (chosen)** — composite key and delete
  rules are visible and testable; room for e.g. ordering later.
- EF skip navigation (implicit join table) — less code, less control.
- Single `GenreId` on Book — user wants many genres per book.

## Calls made by Claude

- Auto-reject pending requests on archive; 409 when deleting a genre in use
  (user accepted both).
- Name uniqueness ignoring case is enforced in the service (compare lowercased),
  plus a unique index on `Slug` in the database (slug is already lowercase).
- Unknown genre id in a book → 400 via a new `BadRequestException` mapped to 400
  (not `ValidationException`, which clashes with DataAnnotations).
- `GET /api/genres/{slug}` rather than by id, for readable frontend links.
