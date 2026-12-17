# Return approval — design

## Why

Today a customer's "return" closes the loan and puts the copy back in stock immediately, on the
customer's word alone. An admin should confirm the book actually came back before either happens,
so loans can't be closed without the book and stock counts stay honest.

## What changes for people

- **Customer:** `POST /api/loans/{id}/return` no longer closes the loan. It marks it *return pending*
  (stores `ReturnRequestedAt = now`). Stock is unchanged. Flagging an already-pending or closed
  loan is a 409.
- **Admin:**
  - `GET /api/loans?returnPending=true` lists loans awaiting confirmation (oldest flag first).
  - `POST /api/loans/{id}/accept-return` closes the loan exactly like today's return
    (`ReturnedAt = now`, stock +1, same concurrency-safe recheck) and emails the customer.
    Only allowed on a pending return.
  - `POST /api/loans/{id}/reject-return` clears `ReturnRequestedAt` (loan is back to normal) and
    emails the customer that the book wasn't received. Only allowed on a pending return.
    The customer may flag it again later.

## Rules while a return is pending

- **Lateness is judged from the customer's flag, not the admin's click.** A loan is overdue when
  it isn't closed and `(ReturnRequestedAt ?? now) > DueAt`. So a slow admin never makes a customer
  overdue, and a customer who flags late stays overdue until accepted. Applies everywhere overdue is
  checked: `LoanModel.IsOverdue`, the admin `?overdue=true` filter, the "no new borrows while overdue"
  rule, and the dashboard's overdue count.
- **No reminder / overdue emails** for loans with a pending return.
- **Can't extend** a loan with a pending return (409; `CanExtend` is false).
- **Still counts toward the 3-book limit** until accepted.
- After a reject, everything reverts to the normal rules against `DueAt`.

## Data

- `Loan.ReturnRequestedAt` (nullable `DateTime`) + migration.
- `LoanModel` gains `ReturnRequestedAt`.
- `INotifications` gains `ReturnAccepted(Loan)` and `ReturnRejected(Loan)`.
- `?status=active|returned` on `/loans/mine` keeps meaning open/closed; a pending return is "active".

## Approaches considered

- **A. Mark on the loan (chosen).** One nullable column; existing loan-based rules gain one check.
  Trade-off: no record of rejected attempts beyond the email.
- B. "Return" as a third request type — rejected: requests point at books, not loans, and every
  borrow/buy query (limits, history, dashboard) would have to filter returns out.
- C. Separate return-request entity like refunds — rejected: a full copy of the refunds machinery
  for an audit trail nobody asked for.

## Non-goals

- Admins closing a loan the customer never flagged.
- History of rejected return attempts.
- Fines or penalties.

## Left to the builder

- Email wording, matching the existing notification style.
- Test coverage following the existing `LoanEndpointTests` / `NotificationTests` patterns; existing
  return tests change to flag → accept.
