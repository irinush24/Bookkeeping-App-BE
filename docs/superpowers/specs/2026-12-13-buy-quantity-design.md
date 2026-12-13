# Buying several copies of a book

Date: 2026-12-13

## Intent

Let a customer buy more than one copy of the same book in one request (e.g.
gifts). This relaxes the original "one book per request" rule only for the
number of copies; one request still holds one book.

## Approaches

- **A. `Quantity` on Buy requests (chosen by the user)** — one column, same
  approve/reject/refund flow.
- B. Orders + order lines (cart) — much larger; separate requests already
  cover several different books.

## Design

- `Request.Quantity` (int, default 1, check `Quantity >= 1`). Existing rows get 1.
- `POST /api/requests { bookId, type, quantity? }` — quantity 1–10, default 1.
  Borrow with quantity other than 1 → 400 (one copy per loan).
- Create: stock must cover the quantity → else 409 "Only N copies left".
- Approve Buy: stock −quantity (same concurrency-safe path; 409 if not enough
  any more). `PurchasePrice` stays the price **per copy**.
- `RequestModel` gains `Quantity` and `TotalPrice` (= price per copy × quantity,
  purchases only).
- Refunds cover the whole purchase: stock +quantity, `Amount` = total paid.
  No partial refunds.
- Dashboard: `period.sales` stays the number of purchases; new
  `period.copiesSold`; `income` = sum of totals; `topBooks.sales` counts copies.
- Still one pending request per book (change the quantity by cancelling and
  asking again).

## Calls made by Claude

- Max 10 copies per request (keeps a typo from emptying the stock).
- Price per copy kept in `PurchasePrice` so existing purchases stay correct.
