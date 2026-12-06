# cohort-10-dotnet-21098-hamna
Cohort 10 — .NET Fullstack (.NET+ReactJS) assignment for Hamna sajid

A task management tool: ASP.NET Core (.NET 10) API, EF Core (code-first) on SQL Server,
Serilog logging, xUnit tests, and a React frontend.

## Solution layout

| Project | Responsibility |
| --- | --- |
| `src/TaskManager.Domain` | Entities (`TaskItem`, `Category`, `ApplicationUser`), enums, role names. No dependencies on infrastructure. |
| `src/TaskManager.Application` | Use-case logic and application exceptions (`NotFoundException`, `ValidationException`, ...). |
| `src/TaskManager.Infrastructure` | EF Core `AppDbContext`, entity configurations, migrations, seed data. |
| `src/TaskManager.Api` | ASP.NET Core host: controllers, Serilog, global exception handling, OpenAPI. |
| `tests/TaskManager.Tests` | xUnit tests. |

## Running locally

Prerequisites: .NET 10 SDK, Docker Desktop.

1. **Start SQL Server**
   ```bash
   cp .env.example .env        # then set a strong MSSQL_SA_PASSWORD
   docker compose up -d
   ```
2. **Give the API its connection string** (stored in user-secrets, never in git):
   ```bash
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" \
     "Server=localhost,1433;Database=TaskManagerDb;User Id=sa;Password=<your password>;TrustServerCertificate=True;MultipleActiveResultSets=True" \
     --project src/TaskManager.Api
   ```
3. **Run the API**: `dotnet run --project src/TaskManager.Api --launch-profile http`
   - In Development, pending migrations are applied on startup.
   - API reference UI: http://localhost:5006/scalar
   - Health check (includes the database): http://localhost:5006/health
4. **Run the tests**: `dotnet test`

## Database migrations (code-first)

```bash
dotnet ef migrations add <Name> --project src/TaskManager.Infrastructure --startup-project src/TaskManager.Api --output-dir Persistence/Migrations
dotnet ef database update      --project src/TaskManager.Infrastructure --startup-project src/TaskManager.Api
```

## Logging and errors

- Serilog writes to the console and to `src/TaskManager.Api/logs/taskmanager-<date>.log` (kept 14 days). Configure it in the `Serilog` section of `appsettings.json`.
- Every unhandled exception becomes an [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) ProblemDetails response and is logged. Expected errors (`AppException` subclasses) map to 400/403/404/409; anything else is a 500 whose details are hidden outside Development.

## Branching

`main` ← `develop` ← `feature/*`. Feature branches are merged into `develop`; `develop` is merged into `main` through a pull request.
