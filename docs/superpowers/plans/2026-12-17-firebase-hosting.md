# Firebase Hosting + Cloud Run Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the API ready to run on Cloud Run behind Firebase Hosting at one address, and document the free deploy.

**Architecture:** Firebase Hosting serves the React app and forwards `/api/**` to the `bookshop-api` Cloud Run service. The auth cookie is renamed to `__session`, the only cookie Hosting forwards. Data Protection keys move from a file volume into Postgres, so cookies survive restarts on a diskless host.

**Tech Stack:** ASP.NET Core 10, EF Core 10 + Npgsql, Microsoft.AspNetCore.DataProtection.EntityFrameworkCore, Docker, Cloud Run, Firebase Hosting, Neon Postgres.

**Spec:** `docs/superpowers/specs/2026-12-17-firebase-hosting-design.md`

## Global Constraints
- Cookie name: `__session`. HttpOnly, SameSite=None, Secure, 7 days sliding: all unchanged.
- Data Protection application name stays `BookshopApp`.
- Cloud Run: service `bookshop-api`, region `europe-west1`, `--max-instances 1`, `--min-instances 0`.
- Secrets only via Secret Manager / `.env`; nothing secret in the image or in git.
- No commits: the user commits.

## Review Focus
1. Container restarts or a new instance: an existing cookie must still sign the user in → Task 2 test `Keys_are_stored_in_the_database`.
2. A browser still holding the old `bookshop.auth` cookie: treated as signed out (401), no error → Task 1 test `Old_cookie_name_is_ignored`.
3. A fresh Neon database: migrations (including the new keys table) run at start-up before the keys are first used. Checked manually in Task 3 (`docker compose up` on an empty volume).
4. docker compose without the keys volume still starts and keeps sign-ins across `docker compose restart api`. Manual check in Task 3.
5. Firebase CDN caching API responses: `__session` is part of Hosting's cache key, and the API sends no public Cache-Control, so responses are not shared. Checked, no code needed.

---

### Task 1: Rename the auth cookie to `__session`

**Files:**
- Modify: `BookshopApp.Api/Program.cs` (`options.Cookie.Name`, plus a comment on why)
- Test: `BookshopApp.Api.Tests/AuthEndpointTests.cs`

- [ ] **Step 1: Update the test.** In the existing sign-in test, change `Assert.StartsWith("bookshop.auth=", cookie)` to `Assert.StartsWith("__session=", cookie)`. Add `Old_cookie_name_is_ignored`: send `GET /api/auth/me` with header `Cookie: bookshop.auth=<value copied from a fresh sign-in>` on a new client without cookies → `401`.
- [ ] **Step 2: Run** `dotnet test --filter AuthEndpointTests` → the sign-in test fails.
- [ ] **Step 3: Set** `options.Cookie.Name = "__session";` with the comment: Firebase Hosting forwards only this cookie to Cloud Run.
- [ ] **Step 4: Run** `dotnet test --filter AuthEndpointTests` → all pass.

### Task 2: Store Data Protection keys in Postgres

**Files:**
- Modify: `BookshopApp.Repository/BookshopApp.Repository.csproj` (add `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore`, version 10.0.x matching the other Microsoft packages)
- Modify: `BookshopApp.Repository/BookshopDbContext.cs`
- Create: migration `AddDataProtectionKeys` in `BookshopApp.Repository/Migrations/`
- Modify: `BookshopApp.Api/Program.cs` (replace the `DataProtection:KeysPath` block)
- Modify: `Dockerfile` (drop `/app/keys` creation and `DataProtection__KeysPath`), `docker-compose.yml` (drop the `dp-keys` volume and its mount)
- Test: `BookshopApp.Repository.Tests/DataProtectionKeyModelTests.cs`, `BookshopApp.Api.Tests/AuthEndpointTests.cs`

**Interfaces:**
- Produces: `BookshopDbContext : DbContext, IDataProtectionKeyContext` with `public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();`

- [ ] **Step 1: Write the tests.** Repository: `DataProtectionKeys_table_is_in_the_model`: `ModelTestHelper.BuildModel().FindEntityType(typeof(DataProtectionKey))` is not null and its table name is `DataProtectionKeys`. API: `Keys_are_stored_in_the_database`: sign in a client, then in a scope `db.DataProtectionKeys.Count()` ≥ 1.
- [ ] **Step 2: Run** `dotnet test` → both fail to compile.
- [ ] **Step 3: Implement.** Add the package and the interface and DbSet. In `Program.cs`: `builder.Services.AddDataProtection().SetApplicationName("BookshopApp").PersistKeysToDbContext<BookshopDbContext>();`, with a comment that the keys are in the database because containers have no lasting disk. Remove the KeysPath lines and the unused `DirectoryInfo` logic. Update the Dockerfile and compose as listed.
- [ ] **Step 4: Add the migration:** `dotnet ef migrations add AddDataProtectionKeys -p BookshopApp.Repository -s BookshopApp.Api`. Check it only creates `DataProtectionKeys` (Id, FriendlyName, Xml).
- [ ] **Step 5: Run** `dotnet test "Bookshop App BE.slnx"` → all pass.

### Task 3: Deploy guide and local check

**Files:**
- Create: `docs/deploy.md`
- Modify: `.env.example` (comment that `DATABASE_URL`-style Neon strings need `SSL Mode=Require` when used outside compose; no new keys)

- [ ] **Step 1: Local check.** `docker compose down -v && docker compose up --build -d`, then `curl -i localhost:$API_PORT/api/books` → 200, and the logs show the migrations applied, including `AddDataProtectionKeys`. Then `docker compose restart api`: a `__session` cookie from before the restart still works on an authenticated endpoint (Review Focus 3, 4).
- [ ] **Step 2: Write `docs/deploy.md`.** Sections, in order, each with exact commands:
  1. One-time setup: create a Firebase project, switch to Blaze, add a $1 budget alert; `gcloud services enable run.googleapis.com artifactregistry.googleapis.com secretmanager.googleapis.com`; create the Artifact Registry repo `bookshop` in `europe-west1`.
  2. Neon: create a project and build the connection string `Host=…;Database=…;Username=…;Password=…;SSL Mode=Require`.
  3. Secrets: `gcloud secrets create` for `db-connection`, `google-client-id`, `smtp-password`; grant the Cloud Run service account `roles/secretmanager.secretAccessor`.
  4. Build & push: `docker build -t europe-west1-docker.pkg.dev/$PROJECT/bookshop/api:latest .` + `docker push` (after `gcloud auth configure-docker europe-west1-docker.pkg.dev`).
  5. Deploy: `gcloud run deploy bookshop-api --image … --region europe-west1 --allow-unauthenticated --max-instances 1 --min-instances 0 --set-secrets ConnectionStrings__BookshopDb=db-connection:latest,Authentication__Google__ClientId=google-client-id:latest,Email__Smtp__Password=smtp-password:latest --set-env-vars Cors__AllowedOrigins__0=https://$PROJECT.web.app,Email__AppUrl=https://$PROJECT.web.app,Admin__Emails__0=…,Email__Smtp__Host=smtp.gmail.com,…`.
  6. React app repo: `firebase.json` with `"rewrites": [{ "source": "/api/**", "run": { "serviceId": "bookshop-api", "region": "europe-west1" } }, { "source": "**", "destination": "/index.html" }]`; the production API base URL is empty or relative (`/api/...`); `firebase deploy --only hosting`.
  7. Google OAuth client: add `https://$PROJECT.web.app` (and `.firebaseapp.com`) to the authorised JavaScript origins.
  8. Redeploying after changes: steps 4–5, plus `firebase deploy` for the front end.
  9. Before presenting: open the site and sign in once to wake the API. Known limit: emails still queued when Cloud Run stops an instance can be lost.
- [ ] **Step 3: Review** that every env var in the guide matches a key the app reads (`Program.cs`, `AuthService`, `appsettings.json`).
