# Phase 4: refunds and dashboard — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Customer refunds with admin approval, then an admin stats endpoint that counts refunds.

**Architecture:** New `Refund` entity + `RefundService` reusing `IBookService.ChangeStockAsync` for the stock change; `StatsService` runs grouped queries. Thin `RefundsController` and `AdminController`.

**Tech Stack:** .NET 10, EF Core 10 (Npgsql; InMemory in tests), xUnit, FakeTimeProvider.

**Spec:** `docs/superpowers/specs/2026-12-13-phase4-refunds-dashboard-design.md`

## Global Constraints

- Additive API; all FKs Restrict; the user commits and applies migrations.
- `Refund.WindowDays = 14` (inclusive); low stock ≤ 2; top books = 5; default period 30 days ending today (UTC days, inclusive).

## Review Focus

- Refund requested exactly 14 days after purchase → allowed; one second later → 409 (Task 2).
- Refunding a Borrow request or a pending Buy → 409, not 404 (Task 2).
- Second admin approving the same refund (version changed) → 409, stock +1 once (Task 2).
- Refund approved in the period for a purchase made before it → counted in refunds, not in sales (Task 3).
- `from > to` → 400; single-day period counts that whole day (Task 3).

---

### Task 1: Refund table
**Files:** `Entities/Refund.cs`, `Configurations/RefundConfiguration.cs`, `BookshopDbContext` (+`Refunds`), `Request.cs` (+`Refunds` nav); test `Repository.Tests/RefundModelTests.cs`.
- [ ] Tests: `Amount` numeric(10,2); `Reason` max 500; xmin version; partial unique index on `PurchaseId` with filter `"Status" IN ('Pending', 'Approved')`; FKs Restrict (covered by existing all-FKs test); `RequestedAt` default now().
- [ ] Implement.

### Task 2: Refund endpoints
**Files:** `Services/RefundService.cs`, `Interfaces/IRefundService.cs`, `Models/RefundModel.cs`, `Api/ApiModels/CreateRefundRequest.cs`, `Api/Controllers/RefundsController.cs`, `RequestModel` (+`RefundedAt`), `RequestService.ToModel`, `Program.cs`; test `RefundEndpointTests.cs`.
- [ ] Tests: happy path (create → approve → stock +1, amount = price paid, purchase shows `refundedAt`); window boundary; not own → 404; borrow / pending buy → 409; duplicate pending → 409; after rejection can ask again; after approval → 409; cancel own pending; customer can't approve (403); queue oldest first; approve twice → 409; concurrent approve → 409 stock once; archived book refundable; reason over 500 → 400.
- [ ] Implement.

### Task 3: Dashboard
**Files:** `Services/StatsService.cs`, `Interfaces/IStatsService.cs`, `Models/DashboardModel.cs`, `Api/Controllers/AdminController.cs`, `Program.cs`; test `DashboardTests.cs`.
- [ ] Tests: customer 403; current counts (pending by type, refunds, active, overdue, low stock order and archived excluded); period sales/income/refunds/net/loans with items just outside the range excluded; default range = last 30 days; top books order; `from > to` → 400.
- [ ] Implement.

### Task 4: Migration + full run
- [ ] `dotnet ef migrations add AddRefunds ...`; check SQL has the filtered unique index.
- [ ] `dotnet test` green.
