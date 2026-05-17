# KnowledgeBase v3 (.NET + React)

Small knowledge-article platform combining an ASP.NET minimal API backend and a Vite + React SPA frontend.

## Overview

- Backend: `KnowledgeBaseApi` — ASP.NET minimal API (targets `net10.0`).
- Frontend: React + Vite (source in `src/`) — development server at `http://localhost:5173`; production build is copied to `KnowledgeBaseApi/wwwroot` and served by the backend.

## Quickstart — Development

1. Backend (runs on port 3000):

```powershell
cd KnowledgeBaseApi
dotnet restore
dotnet run
```

The backend listens on `http://localhost:3000` (see `Program.cs`).

2. Frontend (dev server, port 5173):

```bash
# from repository root
npm install
npm run dev:frontend

# open http://localhost:5173
```

## Build & Run — Production

1. Build frontend and copy to backend `wwwroot`:

```bash
npm ci
npm run build
```

2. Start the backend (serves the built SPA):

```powershell
cd KnowledgeBaseApi
dotnet run --configuration Release
```

## Docker (recommended for local Postgres)

The repo includes `Dockerfile` and `docker-compose.yml` that run two services: `app` and `db` (Postgres).

Start the stack:

```powershell
docker compose up --build
```

The `app` service will read variables from `.env.local` (see **Environment** below). To avoid hardcoding secrets in `docker-compose.yml` the compose file loads `.env.local` via `env_file`.

## Environment

Create a local `.env.local` (the repo includes `.env.example`) and set values appropriate for your environment. Example variables:

- `DATABASE_URL` — optional. If set, the app uses Postgres; otherwise it uses an in-memory store. Examples:
  - .NET connection string style (used by some local workflows):
    `Host=localhost;Port=5432;Database=app_db;Username=postgres;Password=postgres`
  - Postgres URL style (also accepted by many hosts):
    `postgresql://user:password@host:5432/dbname`
- `APP_URL` — URL where app will be available (default: `http://localhost:3000`).
- `FRONTEND_PORT` — Vite dev server port (default: `5173`).
- `GEMINI_API_KEY` — optional (used by AI/chat features in the frontend).
- `ASPNETCORE_ENVIRONMENT` — e.g. `Development` or `Production` (set by docker-compose for containers).

Optional S3 (attachments)
- `AWS_S3_BUCKET` — S3 bucket name to store attachments. If omitted attachments are stored inline (DB or base64).
- `AWS_S3_REGION` — bucket region (e.g. `ap-southeast-2`).
- `AWS_S3_PREFIX` — optional key prefix (e.g. `uploads`).
- `AWS_ACCESS_KEY_ID` and `AWS_SECRET_ACCESS_KEY` — credentials (or rely on instance/profile credentials).

NOTE: `.env.local` is ignored by git; keep secrets out of source control.

## API Endpoints

- `GET /api/health` — health check
- `GET|POST /api/logs` — retrieve and create logs
- `GET|POST /api/categories` — categories list and create
- `GET|POST|PUT|DELETE /api/articles` — manage articles
- `POST /api/auth/signup` — create a user
- `POST /api/auth/signin` — sign in (returns `apiKey`)
- `POST /api/auth/generate-key` — generate API key for a user
- `GET /api/public/v1/articles` + `GET /api/public/v1/categories` — public endpoints (require `x-api-key` header or `apiKey` query)

## S3: Quick setup & test

1. Create an S3 bucket (console or AWS CLI):

```bash
# example
aws s3api create-bucket --bucket my-bucket --region ap-southeast-2 --create-bucket-configuration LocationConstraint=ap-southeast-2
```

2. Create an IAM user or policy with S3 Put/Get/List access for that bucket. Attach the policy to an access key you will use locally or in containers.

3. Add these to `.env.local` (or export in your shell):

```
AWS_S3_BUCKET=my-bucket
AWS_S3_REGION=ap-southeast-2
AWS_S3_PREFIX=uploads
AWS_ACCESS_KEY_ID=AKIA...
AWS_SECRET_ACCESS_KEY=...
```

4. Recreate the app container so it picks up `.env.local`:

```powershell
docker compose up --build -d app
```

5. Test upload (example creates an article with a small base64 attachment):

```bash
curl -X POST http://localhost:3000/api/articles \
  -H "Content-Type: application/json" \
  -d '{"title":"s3-test","content":"ok","status":"Published","author":"me","date":"2026-05-17","attachmentName":"test.txt","attachmentData":"data:text/plain;base64,SGVsbG8gd29ybGQ="}'

curl http://localhost:3000/api/articles
```

If S3 is configured, the article's `attachmentData` will be a public `https://...amazonaws.com/...` URL.

## Data persistence

- Without `DATABASE_URL` the app uses an in-memory store (ephemeral).
- With `DATABASE_URL` set (e.g. the `db` Postgres container from `docker-compose.yml`), data persists to Postgres. Docker compose maps the DB into a named Docker volume `postgres_data`.

## Troubleshooting

- If `dotnet restore` or Docker build fails due to NuGet restore, ensure `KnowledgeBaseApi/NuGet.config` includes nuget.org or run `dotnet restore` locally.
- If uploads to S3 fail, check `docker compose logs app --tail=200` and verify AWS env variables in the running container:

```powershell
docker compose exec app printenv AWS_S3_BUCKET AWS_S3_REGION AWS_S3_PREFIX
```

## Where to look in the code

- Backend entry: `KnowledgeBaseApi/Program.cs`
- DB layer: `KnowledgeBaseApi/Data/DbService.cs`
- S3 helper: `KnowledgeBaseApi/Services/S3Storage.cs`
- Frontend entry: `src/main.tsx` and `src/App.tsx`

---
If you want, I can run the upload test and show the article that references S3, or change uploads to use private objects + presigned URLs. Tell me which.
