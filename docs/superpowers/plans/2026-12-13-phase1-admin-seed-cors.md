# Phase 1: admin bootstrap, user management, sample data, CORS — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make admins possible without DB edits, let admins manage roles, give dev a stocked catalog, and move CORS origins to config.

**Architecture:** Follows the existing layering: logic in `BookshopApp.Services` (throws `NotFoundException`/`ConflictException`), thin controllers in `BookshopApp.Api`, seeding in `BookshopApp.Repository`. Config is bound in `Program.cs`.

**Tech Stack:** .NET 10, ASP.NET Core controllers, EF Core (Npgsql; InMemory in tests), xUnit.

**Spec:** `docs/superpowers/specs/2026-12-13-phase1-admin-seed-cors-design.md`

## Global Constraints

- The user commits; no commit steps.
- Role strings are `"Admin"` / `"Customer"` (enum `UserRole`, JSON string enums).
- Admin emails never committed; `Admin:Emails` empty in repo config.

## Review Focus

- Admin email listed with different casing / surrounding spaces → still promoted (Task 1 test).
- Admin changing own role → 409, even to the same role (Task 2 test).
- Unknown role string in body (e.g. `"Owner"`) → 400, not 500 (Task 2 test).
- Seeding when books already exist → adds nothing (Task 3 test).
- Tests must not get sample books (ApiFactory sets `Seed:SampleBooks=false`; existing book tests stay green).

---

### Task 1: Admin emails promote on sign-in

**Files:**
- Create: `BookshopApp.Services/Models/AdminOptions.cs`
- Modify: `BookshopApp.Services/UserService.cs`, `BookshopApp.Api/Program.cs`, `BookshopApp.Api/appsettings.json`
- Test: `BookshopApp.Api.Tests/UserServiceTests.cs`

**Interfaces:**
- Produces: `public class AdminOptions { public string[] Emails { get; set; } = []; }`; `UserService(BookshopDbContext db, AdminOptions admin)`.

- [ ] Tests: `Listed_email_signs_in_as_Admin` (options `["ANA@example.com "]`, email `ana@example.com` → Role `"Admin"`); `Unlisted_email_stays_Customer`; `Removing_email_from_list_does_not_demote` (sign in as listed, then new service with empty list → still `"Admin"`). Existing tests construct `new(_db, new AdminOptions())`.
- [ ] Run, expect compile failure.
- [ ] Implement: after setting email, `if (admin.Emails.Any(e => e.Trim().Equals(user.Email, OrdinalIgnoreCase))) user.Role = Admin`. Bind `builder.Configuration.GetSection("Admin").Get<AdminOptions>() ?? new()` and register as singleton. Add `"Admin": { "Emails": [] }` to appsettings.json.
- [ ] Run tests, expect pass.

### Task 2: User list and role change

**Files:**
- Modify: `IUserService.cs`, `UserService.cs`
- Create: `BookshopApp.Api/Controllers/UsersController.cs`, `BookshopApp.Api/ApiModels/ChangeRoleRequest.cs`
- Test: `BookshopApp.Api.Tests/UserEndpointTests.cs`

**Interfaces:**
- Produces: `Task<IReadOnlyList<UserModel>> SearchAsync(string? search)`; `Task<UserModel> ChangeRoleAsync(int actingUserId, int userId, UserRole role)`; `record ChangeRoleRequest([Required] UserRole? Role)`.
- Consumes: `ClaimsPrincipalExtensions` for the acting user id.

- [ ] Tests (via `ApiFactory`): customer `GET /api/users` → 403; admin list ordered by name; `?search=ANA` matches name or email; admin promotes customer → 200 role `"Admin"` and the customer can then hit `GET /api/requests` (admin queue) → 200; demote back works; own id → 409; unknown id → 404; `{"role":"Owner"}` → 400.
- [ ] Run, expect fail (404 route).
- [ ] Implement service (`EF.Functions.ILike` not available in InMemory — use `ToLower().Contains`, matching `BookService`) and controller `[Route("api/users")] [Authorize(Roles="Admin")]`: `GET` and `PUT {id:int}/role`.
- [ ] Run tests, expect pass.

### Task 3: Development sample books

**Files:**
- Create: `BookshopApp.Repository/SampleData.cs`
- Modify: `Program.cs`, `appsettings.Development.json`, `BookshopApp.Api.Tests/ApiFactory.cs`
- Test: `BookshopApp.Repository.Tests/SampleDataTests.cs`

**Interfaces:**
- Produces: `public static class SampleData { public static Task<int> SeedBooksAsync(BookshopDbContext db, DateTime now); }` returns number added.

- [ ] Tests: empty DB → adds ≥ 8 books, all with Title, Author, Price > 0, Stock > 0, unique ISBNs; DB with one book → adds 0.
- [ ] Run, expect fail.
- [ ] Implement; in `Program.cs` after `Build()`, when `Seed:SampleBooks` is true, create scope and seed. `appsettings.Development.json`: `"Seed": { "SampleBooks": true }`. `ApiFactory`: `UseSetting("Seed:SampleBooks", "false")`.
- [ ] Run all tests, expect pass.

### Task 4: CORS origins from config

**Files:**
- Modify: `Program.cs`, `appsettings.json`
- Test: `BookshopApp.Api.Tests/CorsTests.cs`

- [ ] Tests: preflight `OPTIONS /api/books` with `Origin: http://localhost:5173` → `Access-Control-Allow-Origin` echoed and `Allow-Credentials: true`; with `Origin: https://evil.example` → no allow-origin header; factory with `Cors:AllowedOrigins:0=https://app.example` allows that origin.
- [ ] Implement: `Cors:AllowedOrigins` array in appsettings.json `["http://localhost:5173"]`; Program reads `GetSection("Cors:AllowedOrigins").Get<string[]>() ?? []`.
- [ ] Run full suite: `dotnet test` → all pass.
