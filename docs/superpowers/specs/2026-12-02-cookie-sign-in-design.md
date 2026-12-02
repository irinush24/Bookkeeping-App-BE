# Cookie sign-in design

Date: 2026-12-02

## Intent

Signing in with Google must create/update the user in the database and keep
them signed in, so later endpoints (books, requests, loans) know who is calling
and whether they are an Admin. Today `/api/auth/verify` validates the Google
token but returns a fake `"simulated-dotnet-jwt-token"`.

## Goals

- `/verify` upserts the user and signs them in with an HttpOnly cookie.
- `GET /api/auth/me` and `POST /api/auth/logout`.
- API returns 401/403 (never redirects) so the React app can react.
- Role-based authorization ready for later endpoints: `[Authorize]`,
  `[Authorize(Roles = "Admin")]`.

## Non-goals

- Books/requests/loans endpoints (next piece).
- Changing the React app (user does that; required changes listed below).
- Configurable CORS origin for the cloud deploy.

## Anti-goals

- Breaking the current frontend sign-in: `/verify` keeps returning `name`,
  `email`, `googleId`.

## Approaches

- **A. HttpOnly sign-in cookie (chosen by the user)** — cookie auth and
  `AllowCredentials` CORS already exist; token not readable by JS.
- B. Self-issued JWT in `Authorization` header — needs signing keys, refresh,
  token in JS storage.

## Decided with the user

- `POST /api/auth/verify { token }`: validate Google token (existing
  `IAuthService`) → find user by `GoogleId`, else create with role `Customer`;
  refresh `Name`, `PictureUrl` (and `Email`) on every sign-in → sign in cookie →
  200 `{ id, googleId, email, name, pictureUrl, role }`. Invalid token → 401.
- Cookie: HttpOnly, `SameSite=None`, `Secure`, 7 days, sliding.
- Claims: user id (`NameIdentifier`), email, name, role. Every request with a
  cookie re-reads the user: a deleted user is signed out and a role change in
  the DB applies immediately (added after the final review).
- Only Google accounts with a verified email can sign in.
- Every POST/PUT/PATCH/DELETE must send `X-Requested-With` (CSRF guard for the
  `SameSite=None` cookie; the React app sends it on every request).
- `GET /api/auth/me` → 200 same shape as `/verify` (read from DB) or 401.
- `POST /api/auth/logout` → clears cookie, 204.
- Remove `/login`, `/callback`, the Google redirect handler and the
  `Microsoft.AspNetCore.Authentication.Google` package. The fake token goes.
- First admin: `UPDATE "Users" SET "Role" = 'Admin' WHERE "Email" = '...';`
  in the Neon SQL editor.

## Calls made by Claude

- Email stored lowercase (fixes the case-sensitive unique index noted in the
  database review).
- `/me` reads the user from the DB; if the user no longer exists → 401.
- Cookie name `bookshop.auth`.

## Frontend changes (for the user)

- `fetch` calls: `credentials: 'include'`; axios: `withCredentials: true`
  and header `X-Requested-With: XMLHttpRequest`.
- Drop `token` from `User`/`AuthResponseModel`; on app start call
  `GET /api/auth/me` to restore the session; Logout calls
  `POST /api/auth/logout`.
