# Cookie Sign-in Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `/api/auth/verify` saves the user and signs them in with an HttpOnly cookie; add `/me` and `/logout`; API answers 401/403 instead of redirecting.

**Architecture:** `UserService` (Services) upserts users through `BookshopDbContext`. `AuthController` builds a cookie principal from the saved user. Cookie auth is the only scheme. Behaviour is pinned by HTTP integration tests (`WebApplicationFactory`) with a fake `IAuthService` and the EF InMemory provider, so no Google or Neon access is needed.

**Tech Stack:** ASP.NET Core 10 cookie auth, EF Core 10, xUnit, `Microsoft.AspNetCore.Mvc.Testing` 10.0.x, `Microsoft.EntityFrameworkCore.InMemory` 10.0.15.

**Spec:** `docs/superpowers/specs/2026-12-02-cookie-sign-in-design.md`

## Global Constraints

- Cookie: name `bookshop.auth`, HttpOnly, `SameSite=None`, `SecurePolicy=Always`, `ExpireTimeSpan` 7 days, sliding expiration.
- Unauthenticated → 401, forbidden → 403; never a 302.
- `/verify` response keeps `name`, `email`, `googleId` (current frontend reads them).
- Emails stored lowercase. New users get `UserRole.Customer`.
- No commits unless the user asks.

## Review Focus

1. Same Google account signs in twice → one user row, same `id` both times (Task 1 test).
2. Google account changes display name or picture → updated on next sign-in (Task 1 test).
3. Admin role changed in DB → takes effect after a new sign-in, and `/me` returns the DB role (Task 2 test).
4. Calling a protected endpoint without a cookie → 401, not a redirect to Google (Task 2 test on `/me`).
5. User row deleted while their cookie is still valid → `/me` returns 401 (Task 2 test).

---

### Task 1: UserService upsert

**Files:**
- Create: `BookshopApp.Services/Interfaces/IUserService.cs`, `BookshopApp.Services/UserService.cs`, `BookshopApp.Services/Models/UserModel.cs`
- Create: `BookshopApp.Api.Tests/` (`dotnet new xunit`, reference `BookshopApp.Api`; add to `Bookshop App BE.slnx`; packages `Microsoft.AspNetCore.Mvc.Testing`, `Microsoft.EntityFrameworkCore.InMemory` 10.0.15)
- Test: `BookshopApp.Api.Tests/UserServiceTests.cs`

**Interfaces:**
- Consumes: `BookshopDbContext`, `User`, `UserRole` (Repository); `GoogleValidationResult` (Services/Models).
- Produces:
  - `record UserModel(int Id, string GoogleId, string Email, string Name, string? PictureUrl, string Role)` in `BookshopApp.Services.Models`
  - `interface IUserService { Task<UserModel> SignInWithGoogleAsync(GoogleValidationResult google); Task<UserModel?> GetByIdAsync(int id); }`
  - `UserService(BookshopDbContext db) : IUserService`, registered scoped in `Program.cs`.

- [ ] **Step 1: Write failing tests** (InMemory `BookshopDbContext`, unique db name per test):
  - `Creates_new_user_as_Customer` — role `"Customer"`, one row in `Users`.
  - `Second_sign_in_returns_same_user` — same `GoogleId` twice → same `Id`, still one row.
  - `Sign_in_updates_name_and_picture`.
  - `Email_is_stored_lowercase` — `"Foo@X.com"` → `"foo@x.com"`.
  - `GetByIdAsync_returns_null_for_unknown_id`.
- [ ] **Step 2: Run** `dotnet test BookshopApp.Api.Tests` — Expected: build FAIL.
- [ ] **Step 3: Implement** `UserService` (find by `GoogleId`; add or update; `SaveChangesAsync`; map to `UserModel` with `Role.ToString()`).
- [ ] **Step 4: Run** `dotnet test BookshopApp.Api.Tests` — Expected: PASS.

### Task 2: Cookie auth and AuthController endpoints

**Files:**
- Modify: `BookshopApp.Api/Program.cs` (cookie-only auth per Global Constraints with `OnRedirectToLogin` → 401, `OnRedirectToAccessDenied` → 403; remove Google handler; register `IUserService`; add `public partial class Program;`)
- Modify: `BookshopApp.Api/BookshopApp.Api.csproj` (remove `Microsoft.AspNetCore.Authentication.Google`)
- Modify: `BookshopApp.Api/Controllers/AuthController.cs` (remove `login`/`callback`; `verify`, `me`, `logout`)
- Test: `BookshopApp.Api.Tests/ApiFactory.cs`, `BookshopApp.Api.Tests/AuthEndpointTests.cs`

**Interfaces:**
- Consumes: `IUserService`, `UserModel` (Task 1); `IAuthService.ValidateGoogleTokenAsync`.
- Produces: `POST /api/auth/verify` → 200 `UserModel` JSON (camelCase) + `bookshop.auth` cookie, 401 on invalid token, 400 on missing token; `GET /api/auth/me` → 200 `UserModel` / 401; `POST /api/auth/logout` → 204. Claims: `ClaimTypes.NameIdentifier` = user id, `Email`, `Name`, `Role`.
- Test helper: `ApiFactory : WebApplicationFactory<Program>` — sets `ConnectionStrings:BookshopDb` to a dummy value, replaces the Npgsql `BookshopDbContext` registration with InMemory (remove `DbContextOptions<BookshopDbContext>` and `IDbContextOptionsConfiguration<BookshopDbContext>`), replaces `IAuthService` with a fake where token `"valid:<googleId>:<email>:<name>"` is valid and anything else invalid; clients use `BaseAddress = https://localhost`.

- [ ] **Step 1: Write failing tests:**
  - `Verify_with_valid_token_returns_user_and_sets_cookie` — 200, `role == "Customer"`, `googleId` present, `Set-Cookie` contains `bookshop.auth`, `httponly`, `samesite=none`, `secure`.
  - `Verify_with_invalid_token_returns_401`.
  - `Me_without_cookie_returns_401_not_redirect`.
  - `Me_after_verify_returns_same_user`.
  - `Me_returns_role_from_database` — set role to Admin in DB after sign-in → `/me` shows `"Admin"`.
  - `Me_returns_401_when_user_deleted`.
  - `Logout_clears_cookie` — after logout, `/me` → 401.
  - `Old_login_endpoint_is_gone` — `GET /api/auth/login` → 404.
- [ ] **Step 2: Run** `dotnet test BookshopApp.Api.Tests` — Expected: tests FAIL (current verify returns fake token, no `/me`).
- [ ] **Step 3: Implement** Program.cs, AuthController changes per Interfaces.
- [ ] **Step 4: Run** `dotnet test` (whole solution) — Expected: all PASS; `dotnet build` 0 errors.
