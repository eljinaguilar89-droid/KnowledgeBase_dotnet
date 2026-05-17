KnowledgeBase v3 (.NET + React)

Summary
-------
This repository contains a small Knowledge Base web app:
- Backend: `KnowledgeBaseApi` — ASP.NET minimal API (targets net10.0)
- Frontend: React + Vite (source in `src/`) — built into `KnowledgeBaseApi/wwwroot` for production

Quickstart — Development
------------------------
1) Backend (run the API on port 3000):

   cd KnowledgeBaseApi
   dotnet restore
   dotnet run

   The backend listens on http://localhost:3000 by default (see Program.cs).

2) Frontend (dev server, port 5173):

   # from repository root
   npm install
   npm run dev:frontend

   Frontend dev server will be available at http://localhost:5173.

Build & Run — Production
------------------------
1) Build the frontend and copy it into the backend's `wwwroot`:

   npm ci
   npm run build

2) Start the backend (it will serve the built SPA):

   cd KnowledgeBaseApi
   dotnet restore
   dotnet run --configuration Release

Docker (optional)
-----------------
The repository includes a `Dockerfile` and `docker-compose.yml`. To run with PostgreSQL:

   docker compose up --build

Environment
-----------
- `DATABASE_URL` (optional): when set (Postgres connection string), the app will persist data to that database. Without it, the app uses an in-memory DB suitable for local testing.
- The Docker compose file sets `ASPNETCORE_ENVIRONMENT=Production` and `DATABASE_URL` for the `db` service.

API / Useful Endpoints (brief)
-------------------------------
- `GET /api/health` — health check
- `GET|POST /api/logs` — retrieve and create logs
- `GET|POST /api/categories` — categories list and create
- `GET|POST|PUT|DELETE /api/articles` — manage articles
- `POST /api/auth/signup` — create a user
- `POST /api/auth/signin` — sign in (returns `apiKey`)
- `POST /api/auth/generate-key` — generate API key for a user
- `GET /api/public/v1/articles` + `GET /api/public/v1/categories` — public endpoints (require `x-api-key` header or `apiKey` query)

Notes
-----
- The Dashboard stat `Total Articles` was updated to only count articles whose `status` is `Published`. The change is in `src/views/DashboardView.tsx`.
- If `npm run lint` fails, it may be due to missing dev-only packages or environment-specific imports; that does not necessarily block running the app.

Where to look next
------------------
- Backend entry: `KnowledgeBaseApi/Program.cs`
- Frontend entry: `src/main.tsx` and `src/App.tsx`
- Dashboard stat change: `src/views/DashboardView.tsx`

If you want, I can start the dev servers now and verify the dashboard counts visually.
