# Backend roadmap

Date: 2026-12-13

Agreed order of work after books/requests/loans. Each phase gets its own
design before coding.

## Phase 1 — gaps (now)
Admin bootstrap from config, user list + role change, development sample
books, CORS origins from config. See `2026-12-13-phase1-admin-seed-cors-design.md`.

## Phase 2 — catalog
- Paging and sorting for `GET /api/books`.
- `IsArchived` on books instead of deleting.
- Genres: a proper table, not just Id + Name (the user asked for more than
  an Id and a Genre field — e.g. slug, description, timestamps, unique name,
  many-to-many with books). Design it carefully.

## Phase 3 — loan lifecycle
- Extend a loan: once, +14 days at most, not when overdue.
- At most 3 active loans per customer.
- Loan and purchase history.

## Phase 4 — later
- Admin dashboard stats (wanted).
- Dockerfile, CI/CD — done later.
- Email notifications — done, see `2026-12-13-email-notifications-design.md`.
