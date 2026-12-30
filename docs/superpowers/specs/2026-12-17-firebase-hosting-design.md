# Hosting on Firebase + Cloud Run

Date: 2026-12-17

## Why
The examiners must be able to open the app from a plain HTTPS link while the team
presents. It should cost nothing.

## Goals
- One address, `https://<project>.web.app`: the React app is served there, and every
  `/api/...` request is forwarded to the API container on Cloud Run.
- Sign-in works in every browser (Safari, Brave and Firefox included).
- $0: everything stays within free tiers.
- A step-by-step deploy guide the team can follow.

## Non-goals
- A custom domain, CI/CD and automatic deploys.
- A separate domain for the API.

## Anti-goals
- Sign-in that breaks for some examiners, or that signs everyone out when the container restarts.
- Secrets baked into the image or committed.
- A surprise bill.

## Approaches
- **A. Firebase Hosting + Cloud Run under one domain (chosen).** Same site, so the cookie
  is first-party. Needs the Blaze plan (card on file), but stays within the free tier.
- B. Cloud Run with its own `run.app` address. The cookie is cross-site, so Safari and Brave block sign-in.
- C. Render free tier. No card, but takes about a minute to wake from sleep, and the cookie is cross-site.
- Separate domains: two `*.web.app` sites are different sites to browsers (cross-site
  cookie). Subdomains of an owned domain would work, but the domain costs money.

## Constraints found
- Firebase Hosting removes every cookie except `__session` before forwarding to Cloud Run.
- Firebase Hosting has a 60 s request timeout. All of our requests are short.
- Cloud Run has no persistent disk, and it stops idle instances (cold start of a few seconds).
- Cloud Run sets `X-Forwarded-Proto`. The image already trusts forwarded headers.

## Design
1. **Cookie name** `bookshop.auth` → `__session`. Everything else about the cookie stays the same.
2. **Sign-in (Data Protection) keys are stored in Postgres** (`DataProtectionKeys` table via
   `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` + a migration), always,
   replacing `DataProtection:KeysPath` and the compose `dp-keys` volume. Restarts and
   new instances then keep users signed in.
3. **Database: Neon free Postgres.** Its connection string goes in Secret Manager, and
   migrations run at start-up as they do now (`Database:MigrateOnStartup`).
4. **Cloud Run service** `bookshop-api`, built from the existing Dockerfile and pushed to Artifact
   Registry. Region `europe-west1` (supports Firebase Hosting rewrites). Max instances 1,
   min instances 0, so it can't run up a bill. Secrets (DB connection string, Google client ID,
   SMTP password) come from Secret Manager; the rest are plain env vars:
   `Cors__AllowedOrigins__0` / `Email__AppUrl` = the web.app URL, and the admin emails.
5. **Firebase Hosting** (in the React app's repo): `firebase.json` rewrites `/api/**` to
   `bookshop-api` first, then `**` to `/index.html`. In production the React app calls `/api/...`
   relative to its own address.
6. **Google sign-in:** add the web.app URL to the OAuth client's authorised JavaScript origins.
7. **Budget alert** of $1 on the billing account.
8. **`docs/deploy.md`** with the exact `gcloud` / `firebase` commands, plus a "before you present"
   step: open the site once to wake the API.

docker compose keeps working locally (minus the keys volume).

## Left to the builder
- Exact `gcloud` flags and the order of the guide's steps.
- Whether queued emails survive a shutdown is not addressed. Instances usually live long
  enough for them to send. Noted in the guide as a known limit.
