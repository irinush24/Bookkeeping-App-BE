# Book delete and per-user history for admins

Date: 2026-12-13

## Why
Admins need to remove books added by mistake, and to look up one customer's
loans, refunds and purchases (e.g. when that customer asks about them).

## Decisions
- `DELETE /api/books/{id}` (admin): deletes the book and its genre links only
  if the book has never had a request of any kind. Otherwise 409
  "This book has orders or loans; archive it instead". Unknown id: 404.
  A request created at the same moment makes the delete fail on the foreign
  key; that is answered with the same 409. Success: 204.
- Admin-only, under `/api/users/{id}`; unknown user: 404. Same shapes and
  order as the customer's own `/mine` lists:
  - `GET loans?status=Active|Returned` (omitted = all)
  - `GET refunds`
  - `GET requests?type=Buy|Borrow&status=...` (purchase history = `type=Buy&status=Approved`)
- Search is unchanged: `search` already matches title, author or genre name.

## Approaches
1. **Delete only untouched books (picked)** — keeps every sale, loan and
   refund intact; archiving stays the way to retire a used book.
2. Delete with all history — rejected: loses income in the dashboard,
   refunds and customers' histories.
