# Deploying to Firebase + Cloud Run

The whole app lives at one address, `https://YOUR-PROJECT.web.app`:

- **Firebase Hosting** serves the React app.
- Every `/api/...` request is forwarded to the **Cloud Run** service `bookshop-api`, which runs
  this repo's Docker image.
- The database is a free **Neon** Postgres.

Everything below stays within free tiers. Firebase needs the Blaze (pay-as-you-go) plan to forward
requests to Cloud Run, which means adding a card. The service is capped at one instance and a
$1 budget alert is set, so you hear about any charge.

In the commands, replace `YOUR-PROJECT` with your Firebase project ID:

```bash
export PROJECT=YOUR-PROJECT
export REGION=europe-west1
export IMAGE=$REGION-docker.pkg.dev/$PROJECT/bookshop/api
```

## 1. One-time setup

1. Install the CLIs: [gcloud](https://cloud.google.com/sdk/docs/install) and
   `npm install -g firebase-tools`. Then sign in with `gcloud auth login` and `firebase login`.
2. Create a project in the [Firebase console](https://console.firebase.google.com), then
   **Upgrade → Blaze**.
3. Budget alert: [Billing → Budgets & alerts](https://console.cloud.google.com/billing/budgets) →
   create a budget of **$1** for the project, with email alerts at 50 % and 100 %.
4. Enable the services and create the image repository:

   ```bash
   gcloud config set project $PROJECT
   gcloud services enable run.googleapis.com artifactregistry.googleapis.com secretmanager.googleapis.com
   gcloud artifacts repositories create bookshop --repository-format=docker --location=$REGION
   gcloud auth configure-docker $REGION-docker.pkg.dev
   ```

## 2. Database (Neon)

1. Create a free project at [neon.tech](https://neon.tech), choosing a region in Europe (for example Frankfurt).
2. In **Connect**, turn **off** "Connection pooling" so you get the direct host (no `-pooler`).
   Migrations run at start-up, and a direct connection is the safe choice for them.
3. Neon shows a `postgresql://user:password@host/dbname?...` URL. Rewrite it in the form the app expects:

   ```
   Host=HOST;Database=DBNAME;Username=USER;Password=PASSWORD;SSL Mode=Require
   ```

The tables are created by the API itself on its first start.

## 3. Secrets

```bash
printf '%s' 'Host=...;Database=...;Username=...;Password=...;SSL Mode=Require' | gcloud secrets create db-connection --data-file=-
printf '%s' 'YOUR-ID.apps.googleusercontent.com' | gcloud secrets create google-client-id --data-file=-
printf '%s' 'GMAIL-APP-PASSWORD' | gcloud secrets create smtp-password --data-file=-

# Let Cloud Run's default service account read them
NUMBER=$(gcloud projects describe $PROJECT --format='value(projectNumber)')
for s in db-connection google-client-id smtp-password; do
  gcloud secrets add-iam-policy-binding $s \
    --member="serviceAccount:$NUMBER-compute@developer.gserviceaccount.com" \
    --role=roles/secretmanager.secretAccessor
done
```

If this fails with "service account does not exist", run `gcloud services enable compute.googleapis.com`
(which creates that account) and repeat the loop.

To change a secret later: `printf '%s' 'new value' | gcloud secrets versions add NAME --data-file=-`,
then redeploy (step 5).

## 4. Build and push the image

From the root of this repo:

```bash
docker build --platform linux/amd64 -t $IMAGE:latest .   # amd64 so it also works when built on a Mac
docker push $IMAGE:latest
```

## 5. Deploy the API

```bash
cp cloudrun-env.example.yaml cloudrun-env.yaml   # first time only; fill it in (git-ignored)

gcloud run deploy bookshop-api \
  --image $IMAGE:latest \
  --region $REGION \
  --allow-unauthenticated \
  --min-instances 0 \
  --max-instances 1 \
  --env-vars-file cloudrun-env.yaml \
  --set-secrets ConnectionStrings__BookshopDb=db-connection:latest,Authentication__Google__ClientId=google-client-id:latest,Email__Smtp__Password=smtp-password:latest
```

Check that it started:
- `gcloud run services logs read bookshop-api --region $REGION` should show the migrations being applied.
- Opening `https://...run.app/api/auth/me` (the URL `deploy` prints) should give `401`, which means
  the API is up and you're not signed in.

Users never use the `run.app` address. The React app reaches the API through Firebase.
Leave the service's **Ingress** on *All*, the default. Firebase's forwarding fails with 403 otherwise.

## 6. React app (in its own repo)

1. `firebase init hosting` in the React repo. Pick the same project and set the public directory to
   the build output (`dist` for Vite). Answer **no** to "single-page app" and "GitHub deploys": the
   rewrites below cover the single-page app.
2. Make `firebase.json` look like this. The `/api/**` rule must come before `**`:

   ```json
   {
     "hosting": {
       "public": "dist",
       "ignore": ["firebase.json", "**/.*", "**/node_modules/**"],
       "rewrites": [
         { "source": "/api/**", "run": { "serviceId": "bookshop-api", "region": "europe-west1" } },
         { "source": "**", "destination": "/index.html" }
       ]
     }
   }
   ```

3. In production the React app must call the API **relative to its own address** (`/api/books`, not
   `https://...run.app/api/books`). It also keeps sending `credentials: "include"` and the
   `X-Requested-With` header, as it does now.
4. `npm run build && firebase deploy --only hosting`

## 7. Google sign-in

In [Google Cloud console → APIs & Services → Credentials](https://console.cloud.google.com/apis/credentials),
open the OAuth client whose ID is in `google-client-id`. Add these to **Authorised JavaScript origins**:

- `https://YOUR-PROJECT.web.app`
- `https://YOUR-PROJECT.firebaseapp.com`

## 8. Redeploying after changes

- API: steps 4 and 5. The new version runs any new migrations when it starts.
- React app: `npm run build && firebase deploy --only hosting`.

The free image storage is 0.5 GB. Delete old images now and then in
[Artifact Registry](https://console.cloud.google.com/artifacts).

### Emails on Cloud Run

By default Cloud Run gives the API CPU **only while it is answering a request**. Emails are sent in
the background after the response, so with the default settings they can stall until the next
request arrives, or be lost if the instance is shut down first. Two choices:

- **For the presentation (recommended):** turn CPU always-on before presenting and
  switch it back afterwards. No rebuild is needed:

  ```bash
  gcloud run services update bookshop-api --region $REGION --no-cpu-throttling   # before
  gcloud run services update bookshop-api --region $REGION --cpu-throttling      # after
  ```

  With CPU always on, Cloud Run bills the whole time an instance is up, which is until about
  15 minutes after the last request. For a few hours of demo that is well inside the free monthly
  allowance. Left on for weeks with steady traffic, it may not be, which is why you switch it back.
- **Otherwise:** leave the default. Emails usually go out while people keep using the site, but some
  may arrive late or not at all.

## Before presenting

- When nobody uses it, the API is turned off. Open the site and sign in a minute before
  you present: the first request after a pause takes a few seconds, and so does the first query to Neon.
- If you want emails to work during the demo, turn CPU throttling off (see "Emails on Cloud Run").
- Anyone who signed in to an older version that used the `bookshop.auth` cookie must sign in again once.

## Known limits

- Firebase Hosting gives each request at most 60 seconds. All API calls are far shorter.
- Emails are queued in memory and sent in the background, which needs CPU after the response (see
  "Emails on Cloud Run"). Queued emails are lost if the instance stops before they are sent.
- Loan reminders run once at every start, which is reliable, and hourly while CPU is available. So
  they catch up after the API has been asleep.
- With `Seed__SampleBooks` on, the sample books are added again on any start where the books table is
  empty. That only happens if every book was deleted.
- The sign-in keys are stored unencrypted in the `DataProtectionKeys` table. Anyone who can read the
  database can forge a sign-in, so guard the Neon connection string like an admin password.

## Local runs

`docker compose up --build` still runs the API and a local Postgres from `.env`
(see `.env.example`). The `dp-keys` volume is no longer used. You can remove it with
`docker volume rm bookshop-app-be_dp-keys`.

With `dotnet run` (where migrations don't run on start), run `dotnet ef database update -p BookshopApp.Repository -s BookshopApp.Api`
after pulling this change. Until you do, signing in fails with a 500, because the `DataProtectionKeys`
table is missing.
