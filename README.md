# KnowledgeBase v3 — .NET 8 Backend

This is the C# / ASP.NET Core 8 migration of KnowledgeBase v3.
The React + TypeScript frontend is **unchanged** — only the backend (previously Node.js/Express) has been replaced.

## Tech Stack

| Layer | Original | Migrated |
|-------|----------|----------|
| Backend | Node.js + Express | **ASP.NET Core 8 (Minimal API)** |
| ORM | Drizzle ORM | **Raw ADO.NET / Npgsql** |
| Auth | bcryptjs | **PBKDF2-SHA512 (built-in)** |
| Frontend | React 19 + Vite + Tailwind | React 19 + Vite + Tailwind *(unchanged)* |
| Database | PostgreSQL | PostgreSQL *(unchanged)* |

## Project Structure

```
KnowledgeBasev3-dotnet/
├── KnowledgeBaseApi/          # .NET 8 Web API
│   ├── Program.cs             # All API routes (Minimal API style)
│   ├── Crypto.cs              # PBKDF2 password hasher (no BCrypt pkg needed)
│   ├── Data/
│   │   ├── DbService.cs       # Data access (in-memory + PostgreSQL)
│   │   └── MockData.cs        # Seed data (same as original)
│   ├── Models/
│   │   └── Models.cs          # C# entity & DTO classes
│   ├── wwwroot/               # Built React SPA goes here
│   ├── appsettings.json
│   └── KnowledgeBaseApi.csproj
├── src/                       # React frontend (unchanged)
├── index.html
├── vite.config.ts             # Added API proxy → localhost:3000
├── package.json
├── Dockerfile                 # Multi-stage: Node build + .NET build + runtime
├── docker-compose.yml
└── README.md
```

## Running Locally (Development)

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8)
- [Node.js 20+](https://nodejs.org/)

### Step 1 — Start the .NET backend

```bash
cd KnowledgeBaseApi
dotnet run
# API available at http://localhost:3000
# Works fully in-memory without a database
```

### Step 2 — Start the React frontend (in a separate terminal)

```bash
npm install
npm run dev:frontend
# Frontend at http://localhost:5173
# API calls are proxied to http://localhost:3000
```

## Running with Docker (Production)

```bash
docker-compose up --build
# App at http://localhost:3000 (serves React + API together)
```

## PostgreSQL Support

The app runs **fully in-memory** without any database — great for development.
To enable PostgreSQL persistence:

1. Add the Npgsql package:
   ```bash
   cd KnowledgeBaseApi
   dotnet add package Npgsql --version 8.0.6
   ```

2. Set the `DATABASE_URL` environment variable:
   ```
   DATABASE_URL=Host=localhost;Port=5432;Database=app_db;Username=postgres;Password=postgres
   ```

   The app creates all tables automatically on startup — no migrations needed.

## API Endpoints

All endpoints are identical to the original Node.js version:

| Method | Path | Description |
|--------|------|-------------|
| GET | /api/health | Health check |
| GET | /api/articles | List all articles |
| POST | /api/articles | Create article |
| PUT | /api/articles/:id | Update article |
| DELETE | /api/articles/:id | Delete article |
| GET | /api/categories | List categories |
| POST | /api/categories | Create category |
| POST | /api/auth/signup | Register user |
| POST | /api/auth/signin | Sign in |
| POST | /api/auth/generate-key | Generate API key |
| GET | /api/users | List users |
| PUT | /api/users/:id/role | Update user role |
| DELETE | /api/users/:id | Delete user |
| GET | /api/logs?date=YYYY-MM-DD | Get system logs |
| POST | /api/logs | Create log entry |
| GET | /api/public/v1/articles | Public API (requires API key) |
| GET | /api/public/v1/categories | Public API (requires API key) |

## Password Compatibility Note

The original app used `bcryptjs`. The .NET version uses **PBKDF2-SHA512** (built-in .NET crypto).
Existing BCrypt hashes in the database will not verify — users will need to reset passwords,
or you can add the `BCrypt.Net-Next` NuGet package and update `Crypto.cs` to delegate to it.
