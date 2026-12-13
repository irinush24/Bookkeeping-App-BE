# Phase 1: admin bootstrap, user management, sample data, CORS config

Date: 2026-12-13

## Intent

Today every user signs in as Customer and the only way to get an admin is
editing the database, so the admin features can't be used. Also: the frontend
needs data to show in development, and the React origin is hard-coded.

## Goals

1. `Admin:Emails` config list: a user whose email is listed becomes Admin when
   they sign in (case-insensitive).
2. Admin-only user management:
   - `GET /api/users?search=` — name or email contains, case-insensitive,
     ordered by name.
   - `PUT /api/users/{id}/role { role: "Admin" | "Customer" }` — 404 unknown
     user; 409 when an admin tries to change their own role (can't lock
     yourself out, and there is always at least one admin).
3. Sample books in development when the Books table is empty.
4. CORS origins from `Cors:AllowedOrigins` (default `http://localhost:5173`).

## Non-goals

Paging users, deleting users, audit log of role changes.

## Approaches

- **Config list promotes on sign-in (chosen)** — no extra tooling; real admin
  emails live in user secrets / env vars, not the repo.
- One-off CLI command / SQL script to promote — extra step for every dev.
- First user to sign in becomes admin — unsafe once deployed.

## Calls made by Claude

- Config only promotes; removing an email from the list does not demote
  (use the role endpoint). A listed admin who is demoted is promoted again on
  their next sign-in — the config wins.
- `AdminOptions` is a plain class bound in `Program.cs` and passed to
  `UserService`, so Services needs no Options package.
- Role changes apply on the next request (existing `UserPrincipal.ValidateAsync`).
- Sample data runs only when `Seed:SampleBooks` is true (set in
  `appsettings.Development.json`; tests turn it off). It does not run
  migrations. No demo customer: users can only sign in through Google, so a
  seeded customer couldn't log in.
- `Admin:Emails` is empty in the repo; set it with
  `dotnet user-secrets set "Admin:Emails:0" "you@gmail.com"`.
