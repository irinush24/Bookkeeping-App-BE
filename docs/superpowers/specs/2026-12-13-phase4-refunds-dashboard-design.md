# Phase 4: refunds and admin dashboard

Date: 2026-12-13

## Intent

Let customers give back a book they bought (the way real bookshops and the EU
14-day right of withdrawal work), with an admin confirming the book came back;
then give admins one screen of numbers that already accounts for refunds.
Refunds come first so the dashboard's income figures are right from day one.
There are no real payments: a refund is a record plus the copy back in stock.

## Constraints

- Additive API only (frontend uses only `/auth/*`).
- Docker and CI/CD stay out (user: later).
- Every foreign key Restrict (project rule).

## 1. Refunds (approval required — chosen by the user)

`Refunds` table: `Id`, `PurchaseId` (→ `Requests`, the approved Buy),
`Status` (reuses `RequestStatus`: Pending/Approved/Rejected/Cancelled),
`Reason` (optional, max 500), `RequestedAt`, `DecidedAt`, `DecidedByUserId`
(→ `Users`), `Amount` (numeric(10,2), set on approval = the purchase's
`PurchasePrice`), `Version` (xmin).
Partial unique index on `PurchaseId` where Status is Pending or Approved:
at most one live refund per purchase, enforced by the database too.

Endpoints (signed in):
- `POST /api/refunds { purchaseId, reason? }` — own purchase only (others/unknown
  → 404); must be an approved Buy (else 409); within 14 days of the purchase's
  approval, inclusive (else 409); none pending or approved already (409).
- `GET /api/refunds/mine` — newest first.
- `POST /api/refunds/{id}/cancel` — own, Pending only.
- `GET /api/refunds?status=` — Admin queue, default Pending, oldest first.
- `POST /api/refunds/{id}/approve` — Admin, Pending only: stock +1 (same
  concurrency-safe path as returns), `Amount` = price paid.
- `POST /api/refunds/{id}/reject` — Admin, Pending only.
- Archived books can still be refunded.

`RefundModel(Id, PurchaseId, BookId, BookTitle, UserId, UserName, Status,
Reason, RequestedAt, DecidedAt, Amount)`. `RequestModel` gains `RefundedAt`
(when an approved refund exists) so purchase history shows it.

## 2. Dashboard

`GET /api/admin/stats?from=YYYY-MM-DD&to=YYYY-MM-DD` — Admin.
Dates are whole UTC days, both inclusive; default the last 30 days ending
today; `from > to` → 400.

```
{
  "current": { pendingBorrowRequests, pendingBuyRequests, pendingRefunds,
               activeLoans, overdueLoans,
               lowStockBooks: [{ id, title, stock }] },   // stock ≤ 2, not archived, lowest first
  "period":  { from, to, sales, income, refunds, refundedAmount, netIncome, loansStarted },
  "topSellers":  [{ bookId, title, sales, loans }],      // top 5 by copies sold (books never bought excluded)
  "mostPopular": [{ bookId, title, sales, loans }]       // top 5 by copies sold + loans
}
```

- Sales/income: Buy requests approved in the period (by `DecidedAt`), sum of
  `PurchasePrice`. Refunds/refundedAmount: refunds approved in the period.
  `netIncome = income − refundedAmount` (can be negative).
- Loans started: `BorrowedAt` in the period.
- Top books ties: by title, then id.

## Approaches

- **Separate `Refunds` table linked to the purchase (chosen)** — refunds have
  their own lifecycle and amount; the purchase row stays untouched as history.
- Reuse `Requests` with a `Refund` type — mixes two lifecycles; `BookId`/price
  duplicated, harder to keep one-refund-per-purchase.
- A `RefundedAt` column on the purchase only — no approval step, which the
  user wants.

## Calls made by Claude

- 14-day window counted from the purchase's approval (`DecidedAt`), inclusive.
- Low stock threshold: 2 copies.
- Refund approval conflicts (two admins) → 409, like request decisions.
