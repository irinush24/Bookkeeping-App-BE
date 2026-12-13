# Phase 3: loan lifecycle — extension, borrow limits, history

Date: 2026-12-13

## Intent

Give customers a fair, predictable borrowing experience: one chance to keep a
book longer, a cap on how many books one person holds, no new borrows while
they owe one back, and a way to see their past loans and purchases.

## Constraints

- Additive only: the frontend uses only `/auth/*` today; existing endpoints
  keep their behaviour when the new filters are omitted.
- One migration (`Loans.ExtendedAt`; `xmin` needs no SQL).

## 1. Extension

`POST /api/loans/{id}/extend` — own loan only (others → 404).
- `DueAt += 14 days` (from the current due date), `ExtendedAt = now`.
- Once per loan; returned → 409; overdue (`now > DueAt`) → 409
  "Overdue loans can't be extended; please return the book".
- `LoanModel` gains `ExtendedAt` and `CanExtend`
  (not returned, not extended, not overdue).

## 2. Borrow rules (Borrow requests only; Buy unaffected; admins included)

On create:
- Any active overdue loan → 409 "Return your overdue books before borrowing more".
- Active loans + pending Borrow requests ≥ 3 → 409
  "You can have at most 3 books on loan, including pending borrow requests".

On approve (re-checked for the requester, excluding the request itself):
- Requester has an overdue active loan → 409.
- Requester has ≥ 3 active loans → 409.

## 3. History

- `GET /api/loans/mine?status=active|returned` (omitted = all, as today).
- `GET /api/requests/mine?type=Borrow|Buy&status=Pending|Approved|Rejected|Cancelled`
  (omitted = all). Purchases = `type=Buy&status=Approved`.
- Unknown enum values → 400.

## Approaches

- **Checks in the services + xmin on Loan (chosen)** — matches how Book and
  Request already guard concurrent changes; testable with InMemory.
- Conditional `UPDATE ... WHERE` (ExecuteUpdate) — atomic but not supported
  by the InMemory test provider.
- Database trigger for the limit — hidden logic, hard to test.

## Calls made by Claude

- Loan gets an `xmin` `Version`; extend and return conflict → 409
  "This loan was changed at the same time; try again".
- The 3-loan cap can be exceeded only if two of one person's requests are
  approved at the exact same instant; accepted (rare, admin-driven).
- `Loan.MaxActiveLoans = 3`, `Loan.ExtensionDays = 14`.
- "Overdue" means `now > DueAt`, same as the existing `IsOverdue`.
