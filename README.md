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
| `tests/TaskManager.Tests` | xUnit unit and API integration tests (see Testing). |
| `client` | React + TypeScript frontend ("Ledger"), built with Vite. |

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
3. **Set the auth secrets** (JWT signing key and the default admin's password):
   ```bash
   dotnet user-secrets set "Jwt:SigningKey" "<random string, 32+ characters>" --project src/TaskManager.Api
   dotnet user-secrets set "DefaultAdmin:Password" "<password with upper, lower and a digit>" --project src/TaskManager.Api
   ```
   On first start the API creates the admin `admin@taskmanager.local` (change it under `DefaultAdmin` in `appsettings.json`).
   View your local secrets any time with `dotnet user-secrets list --project src/TaskManager.Api`.
4. **Run the API**: `dotnet run --project src/TaskManager.Api --launch-profile http`
   - In Development, pending migrations are applied on startup.
   - API reference UI: http://localhost:5006/scalar
   - Health check (includes the database): http://localhost:5006/health
5. **Run the frontend** (Node 20+), in a second terminal:
   ```bash
   cd client
   npm install
   npm run dev
   ```
   Open http://localhost:5173. The dev server proxies `/api` to the API on port 5006, so no CORS setup is needed.
6. **Run the tests**: `dotnet test` for the API, `npm test` in `client/` for the frontend.

## Authentication and roles

- JWT bearer tokens (ASP.NET Core Identity for users, passwords and lockout). Every endpoint requires a signed-in user unless marked otherwise.
- Two roles: **Admin** (one created by default, sees and assigns all tasks) and **User** (everyone who signs up; works only with their own tasks).
- Passwords need 8+ characters with upper case, lower case and a digit. Five failed logins lock the account for 15 minutes. Login and register are rate limited to 10 requests per minute per IP.

| Method | Route | Access | Purpose |
| --- | --- | --- | --- |
| POST | `/api/auth/register` | anyone | Create a User account, returns a token |
| POST | `/api/auth/login` | anyone | Returns `{ accessToken, expiresAt, user }` |
| GET | `/api/auth/me` | signed in | Current user's profile |
| GET | `/api/users` | Admin | All users (for assigning tasks) |

## Tasks API

Visibility rule: **admins see every task; users see only tasks assigned to them.** A task outside your scope returns 404, so its existence is not revealed.
Assignment rule: a user's new task is always assigned to themselves (naming anyone else returns 403); admins can assign or reassign to any user.

| Method | Route | Access | Purpose |
| --- | --- | --- | --- |
| GET | `/api/tasks` | signed in | Search, filter, sort and page (see below) |
| GET | `/api/tasks/{id}` | signed in | Task detail |
| POST | `/api/tasks` | signed in | Create a task |
| PUT | `/api/tasks/{id}` | signed in | Update all fields (omit `assignedToId` to keep the assignee) |
| PATCH | `/api/tasks/{id}/status` | signed in | Change only the status |
| DELETE | `/api/tasks/{id}` | signed in | Delete a task |
| GET | `/api/dashboard/summary` | signed in | Counts by status plus overdue / due this week (all tasks for admins) |
| GET | `/api/categories` | signed in | Categories with their colours |
| POST/PUT/DELETE | `/api/categories[/{id}]` | Admin | Manage categories |

`GET /api/tasks` query parameters: `search` (title or description), `status` (`Pending`, `InProgress`, `Completed`), `priority` (`Low`, `Medium`, `High`, `Critical`), `categoryId`, `assignedToId`, `dueFrom`, `dueTo`, `overdue`, `sortBy` (`CreatedAt`, `UpdatedAt`, `DueDate`, `Priority`, `Status`, `Title`), `sortDescending`, `page`, `pageSize` (max 100).

Enums are sent and returned as strings. All timestamps are UTC (ISO 8601 with `Z`).

To call protected endpoints from the Scalar UI, log in, copy `accessToken`, and paste it into the Bearer auth field.

## Real-time updates (SignalR)

Signed-in clients connect to the hub at `/hubs/tasks` with the same JWT; WebSocket requests pass it as `?access_token=`, which is accepted only on `/hubs` paths. After every create, edit, status change or delete, the API pushes a `TaskChanged` message:

```json
{ "kind": "StatusChanged", "taskId": "…", "title": "Pay rent", "status": "Completed", "actorId": "…", "actorName": "Sara Khan" }
```

- Each connection joins a group for its user, and admins also join `admins`. A change goes to the task's assignee (and the previous assignee after a reassignment) and to every admin, so nobody hears about tasks they cannot see.
- Messages carry no task details. Clients refetch through the REST API, so the normal visibility rules still apply.
- The frontend refreshes its lists, cards and dashboard counts on every message. It shows a notice when someone else made the change, and a Live / Reconnecting / Offline indicator in the masthead. After a dropped connection it reconnects and refetches whatever it might have missed.

## Export and import

- `GET /api/tasks/export?format=csv|json` downloads the visible tasks. It takes the same filters and sort order as `GET /api/tasks`, and paging is ignored. Users export their own tasks; admins export everyone's.
- `POST /api/tasks/import` (multipart, field `file`, `.csv` or `.json`, up to 1 MB and 1,000 tasks) creates tasks from a file in the export layout. Columns: `Title` (required), `Description`, `Status`, `Priority`, `DueDate`, `Category` (an existing name), `AssignedTo` (email). Any other columns are ignored, so an exported file imports back as it is.
- Imports are **all or nothing**. Every row is checked with the same rules as the form, including assignment: users can only import tasks for themselves. If any row fails, nothing is saved, and the 400 response lists the problems by row (`"Row 3"` for CSV, which matches spreadsheet line numbers; `"Item 2"` for JSON).
- CSV cells that start with `=`, `+`, `-` or `@` are exported with a leading apostrophe, so spreadsheet apps don't run them as formulas. Import removes the apostrophe again.
- In the app: **Export · CSV · JSON** on the task list exports what the current filters show, and **Import** opens a page with a drop zone, a column guide and a CSV template.

## Frontend

The UI is designed as an editorial "ledger": warm paper, a Fraunces serif for headings, IBM Plex Sans for the interface and IBM Plex Mono for dates and metadata. Tasks are index cards edged in their category colour. Fonts are bundled through Fontsource, so nothing loads from external CDNs.

| Screen | Route | What it does |
| --- | --- | --- |
| Sign in / Sign up | `/login`, `/register` | Authentication; password rules checked before submitting; redirects to the overview |
| Overview (dashboard) | `/` | Pending / in progress / completed counts (all tasks for admins), overdue and due-this-week, up next, recently completed |
| Task list | `/tasks` | Cards with search, status, priority, category, assignee (admin), overdue and sort filters; filters live in the URL; click a status stamp to advance it |
| Task detail | `/tasks/:id` | All fields, quick status change, edit, delete with confirmation |
| New / edit task | `/tasks/new`, `/tasks/:id/edit` | Title, notes, category, priority, status, due date; admins also choose the assignee |
| Profile | `/profile` | User details, role, counts, sign out |

Useful scripts in `client/`: `npm run dev`, `npm run build`, `npm test`, `npm run coverage`, `npm run lint`.

## Testing

Neither suite needs Docker or a running database.

**Backend** (`tests/TaskManager.Tests`, xUnit):

| Folder | What it covers |
|---|---|
| `Application/` | Services against an in-memory database: auth, task rules (visibility, assignment, filters, sorting, paging), categories, dashboard counts |
| `Infrastructure/` | Audit timestamps, JWT issuing, default-admin seeding with real ASP.NET Identity |
| `Api/` | The real HTTP pipeline via `WebApplicationFactory`: routing, JWT auth, role checks, model validation, ProblemDetails errors, JSON enum handling, rate limiting |

The API tests start the actual `Program` in a `Testing` environment and swap SQL Server for an in-memory database. They create users and tokens directly, so they never trip the login rate limit (`RateLimiting:AuthPermitLimit`, 10 per minute by default).

**Frontend** (`client/`, Vitest + Testing Library): helpers, components and every page. Page tests render the whole app, with its router, React Query and auth provider, against an in-memory fake of the API (`src/test/fakeApi.ts`). Like the real API, the fake rejects requests that have no bearer token.

**Coverage** (both formats are what SonarQube reads):

```bash
dotnet test --settings coverage.runsettings --results-directory TestResults   # OpenCover + Cobertura XML
cd client && npm run coverage                                                 # client/coverage/lcov.info
```

## Code quality (SonarQube)

SonarQube Community Build runs locally in Docker next to SQL Server, under the compose profile `quality`. It is served on port **9100**, because 9000 is often taken by Hadoop or MinIO. Set `SONAR_PORT` in `.env` to use another port. The scripts need PowerShell, Docker and Node.

```powershell
docker compose --profile quality up -d     # SQL Server + SonarQube (needs about 2 GB of memory)
./scripts/sonar-setup.ps1                  # once; safe to re-run
./scripts/sonar-analyze.ps1                # tests with coverage, then analysis of both projects
./scripts/sonar-analyze.ps1 -Target api    # or just one: api | client
```

**`sonar-setup.ps1`**
- Replaces the default `admin/admin` login with a generated password, saved as `SONAR_ADMIN_PASSWORD` in the git-ignored `.env`.
- Creates two projects, `taskmanager-api` and `taskmanager-client`.
- Creates an analysis token, stored in `.env` as `SONAR_TOKEN`.
- Sets up the quality profiles and the quality gate described below.

**`sonar-analyze.ps1`**
- Runs the backend through `dotnet-sonarscanner`, a local tool listed in `dotnet-tools.json`. It builds, runs the tests with `coverage.runsettings`, and sends OpenCover coverage.
- Runs the frontend through `@sonar/scan`, using `client/sonar-project.properties` and the lcov output of `npm run coverage`.
- Waits for each quality gate and fails if a gate fails.

Open http://localhost:9100 and sign in as `admin` with the password from `.env` to browse the results.

| Setting | Value |
|---|---|
| Quality profiles | `TaskManager` for C#, TypeScript, JavaScript and CSS, each extending *Sonar way comprehensive*. The server default, *Sonar way core*, leaves out most maintainability rules. |
| Quality gate `TaskManager` | On overall code: coverage ≥ 80%, duplication ≤ 3%, reliability, security and maintainability ratings all A, and 100% of security hotspots reviewed |
| Excluded | EF Core migrations; test files are analysed as tests, not sources |

The one deliberate `NOSONAR` is `role="list"` on the task card grid. It looks redundant, but Safari drops list semantics from a `<ul>` styled with `list-style: none`, and the role restores them.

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
