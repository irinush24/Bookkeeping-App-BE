# Books, requests and loans API design

Date: 2026-12-02

## Intent

The core of the Bookshop app: customers borrow or buy books by request, admins
approve requests and manage stock, customers return borrowed books. Builds on
the database schema (`2026-12-02-database-schema-design.md`) and cookie sign-in
(`2026-12-02-cookie-sign-in-design.md`).

## Goals

- Backend endpoints for books, requests and loans with role checks.
- Stock stays correct: approve −1, return +1, restock +n, never below 0.

## Non-goals

- Frontend screens (later round).
- Shopping cart or multi-book orders (user chose one request per click).
- Deleting books, pagination, fines, payments.

## Approaches

- **A. One request per Borrow/Buy click (chosen by the user)** — matches the
  existing schema; no cart.
- B. Browser cart submitted as several requests — not needed now.
- C. Orders table with quantities — schema redesign.

## Endpoints (all require sign-in)

**Books**
- `GET /api/books?search=` — title/author contains, case-insensitive.
- `GET /api/books/{id}`
- `POST /api/books`, `PUT /api/books/{id}` — Admin. Title, Author required;
  Price ≥ 0; Stock ≥ 0 (create only). Duplicate ISBN → 409.
- `POST /api/books/{id}/restock { quantity }` — Admin, quantity 1–1000.

**Requests**
- `POST /api/requests { bookId, type }` — Customer or Admin. 404 unknown book;
  409 when out of stock, or the user already has a pending request or an
  active loan for that book.
- `GET /api/requests/mine`
- `POST /api/requests/{id}/cancel` — own request, only while Pending.
- `GET /api/requests?status=` — Admin queue (default Pending), oldest first.
- `POST /api/requests/{id}/approve` — Admin. Pending only; stock −1 (409 when
  0); Borrow → Loan due in 14 days; Buy → `PurchasePrice` = book price.
- `POST /api/requests/{id}/reject` — Admin, Pending only.

**Loans**
- `GET /api/loans/mine`
- `POST /api/loans/{id}/return` — own active loan; stock +1.
- `GET /api/loans?overdue=true` — Admin; without the flag, all active loans.

## Decided with the user

- Backend only; one request per click; the rules above (no duplicate
  pending/active per book, no loan limit, sign-in required to browse,
  customers return books themselves).

## Calls made by Claude

- Errors: services throw `NotFoundException` / `ConflictException`; the API
  maps them to 404 / 409 ProblemDetails. Validation errors → 400.
- Other users' requests/loans answer 404 (don't reveal they exist).
- Stock changes retry up to 3 times on a concurrency conflict (Books `xmin`);
  after reloading, approving the last copy twice gives "out of stock".
- Time comes from `TimeProvider` so due dates and overdue can be tested.
- Admins may also create requests (they are users too).
