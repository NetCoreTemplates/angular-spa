# AGENTS.md

This file provides guidance to AI Agents when working with code in this repository.

## Project Overview

This is a ServiceStack Angular SPA template combining .NET 10.0 backend with Angular 21 frontend. The project uses a layered architecture with clear separation between API, business logic, DTOs, and frontend. Uses ASP.NET Core Identity for auth, OrmLite for application data, and Entity Framework Core for Identity data management.

## Skills

<!-- sync:skills -->
Read the skill for the task before starting it, even if your tools don't load skills automatically:

| Task | Skill |
|---|---|
| Add or change database tables, migrations, CRUD or query APIs | [autoquery](.claude/skills/autoquery/SKILL.md) |
| Create, protect, call or test any other API | [servicestack-api](.claude/skills/servicestack-api/SKILL.md) |
| Send emails, or run slow, retryable or scheduled work | [servicestack-jobs](.claude/skills/servicestack-jobs/SKILL.md) |
| Accept, store and serve uploaded files | [servicestack-uploads](.claude/skills/servicestack-uploads/SKILL.md) |
<!-- /sync:skills -->

For the UI:

- Load or save data, forms, grids and auth in Angular: [servicestack-angular](.claude/skills/servicestack-angular/SKILL.md)

## Rules

- Never edit `MyApp.Client/src/dtos.ts`. It's generated from the C# DTOs when the .NET App starts
- Angular components are standalone and use signals. There are no NgModules
<!-- sync:rules -->
- APIs without an auth attribute, like `[ValidateHasRole]`, are public
- Use OrmLite for application data. Entity Framework is only for Identity tables
<!-- /sync:rules -->
<!-- sync:rules-autoquery -->
- Use AutoQuery for CRUD and queries. Only write a Service for what it can't do
- Never edit a migration that others may have run. Add a new one
<!-- /sync:rules-autoquery -->
<!-- sync:rules-client -->
- `client.api()` never throws. Check `api.succeeded` or `api.error` instead of using `try/catch`
<!-- /sync:rules-client -->

## Common Commands

Requires .NET 10 and Node 24. Run each from the folder shown:

```bash
cd MyApp && dotnet watch               # Start .NET and Angular at https://localhost:5001
cd MyApp && npm run migrate            # Run new migrations (OrmLite and EF Core)
cd MyApp && npm run rerun:last         # Revert and re-run the last migration, deleting its data
cd MyApp && npm run ui:build           # Build Tailwind CSS for Razor Pages

dotnet test MyApp.Tests                # Backend tests

cd MyApp.Client && npm install         # Install frontend dependencies
cd MyApp.Client && npm run build       # Production build, also type checks templates
cd MyApp.Client && npm test -- --watch=false --browsers=ChromeHeadless  # Frontend tests, needs Chrome
```

- If .NET can't configure HTTPS, run `dotnet dev-certs https`

<!-- sync:run-app -->
### Running the App

`dotnet watch` is for developers. AI Agents should run the App in the background from the `MyApp` folder with `dotnet run`, as stopping `dotnet watch` can leave the App running:

```bash
dotnet run > /tmp/myapp.log 2>&1 &
until curl -ksfo /dev/null https://localhost:5001/up || ! kill -0 $!; do sleep 1; done    # Wait until it's ready
```

- If it stops instead, check the log for errors
- Stop it and run it again after changing C# code. New APIs return a 404 until the App is restarted, even with hot reload
- If port 5001 is already in use, the user may be running the App. Ask before stopping it
- Stop the App when you're finished
<!-- /sync:run-app -->

## Development Workflow

<!-- sync:workflow -->
1. Start the App, see [Running the App](#running-the-app)
2. Change the C# DTOs, Services or migrations
3. Run any new migrations, then restart the App, which also updates generated DTOs
4. Change the UI
<!-- /sync:workflow -->
5. Before finishing, run `dotnet test MyApp.Tests`, `npm run build` and the frontend tests

<!-- sync:tests -->
Backend tests for real features should follow [BookingsTests.cs](MyApp.Tests/BookingsTests.cs), which runs the whole App in-memory with a new database. Test that users without access are refused.
<!-- /sync:tests -->

<!-- sync:users -->
### Development users

Created with an empty database, all with the password `p@55wOrd`:

| User | Roles |
|---|---|
| `admin@email.com` | Admin, Manager, Employee |
| `manager@email.com` | Manager, Employee |
| `employee@email.com` | Employee |
| `test@email.com` | None |

To call a protected API with `curl`, see Verify in the [servicestack-api](.claude/skills/servicestack-api/SKILL.md) skill.
<!-- /sync:users -->

## Architecture

### Hybrid Development/Production Model

**Development Mode:**
- `dotnet watch` from MyApp starts .NET (port 5001) and Angular dev server (port 4200), accessible via `https://localhost:5001`
- ASP.NET Core proxies requests to Angular dev server via `NodeProxy` (configured in [Program.cs](MyApp/Program.cs))
- Hot Module Replacement (HMR) enabled via WebSocket proxying using `MapNotFoundToNode`, `MapNextHmr`, `RunNodeProcess`, `MapFallbackToNode` in [Program.cs](MyApp/Program.cs)

**Production Mode:**
- Angular builds app to `MyApp.Client/dist/`, which is copied to `MyApp/wwwroot/` when published
- ASP.NET Core serves static files directly from `wwwroot` - no Node.js required
- Fallback to `index.html` for client-side routing

<!-- sync:startup -->
### Modular Startup Configuration

AppHost uses .NET's `IHostingStartup` pattern to split configuration across multiple files in `MyApp/`:
- [Configure.AppHost.cs](MyApp/Configure.AppHost.cs) - Main ServiceStack AppHost registration
- [Configure.Auth.cs](MyApp/Configure.Auth.cs) - ServiceStack AuthFeature with ASP.NET Core Identity integration
- [Configure.AutoQuery.cs](MyApp/Configure.AutoQuery.cs) - AutoQuery features and audit events
- [Configure.Db.cs](MyApp/Configure.Db.cs) - Database setup (OrmLite for app data, EF Core for Identity)
- [Configure.Db.Migrations.cs](MyApp/Configure.Db.Migrations.cs) - Runs OrmLite and EF DB Migrations and creates initial users
- [Configure.BackgroundJobs.cs](MyApp/Configure.BackgroundJobs.cs) - Background job processing
- [Configure.HealthChecks.cs](MyApp/Configure.HealthChecks.cs) - Health monitoring endpoint

This pattern keeps [Program.cs](MyApp/Program.cs) clean and separates concerns. Each `Configure.*.cs` file is auto-registered via `[assembly: HostingStartup]` attribute.
<!-- /sync:startup -->

### Project Structure

```
MyApp/                         # .NET Backend (hosts both .NET and Angular)
├── Configure.*.cs             # Modular startup configuration
├── Migrations/                # EF Core Identity migrations + OrmLite app migrations
├── Pages/                     # Identity Auth Razor Pages
└── wwwroot/                   # Production static files (from MyApp.Client/dist)

MyApp.Client/                  # Angular Frontend
├── src/
│   ├── app/                   # Pages and their components
│   │   ├── app.routes.ts      # Routes
│   │   └── bookings/          # Example list, create and edit pages
│   ├── components/            # Reusable Tailwind components, ApiState
│   ├── services/              # AuthService
│   ├── dtos.ts                # Auto-generated from C# on .NET App startup
│   ├── guards.ts              # Route guards
│   └── styles.css             # Tailwind CSS
└── angular.json               # Angular CLI configuration

MyApp.ServiceModel/            # DTOs & API contracts
└── *.cs                       # C# data models and Request/Response DTOs

MyApp.ServiceInterface/        # Service implementations
├── Data/                      # EF Core DbContext and Identity models
└── *Services.cs               # ServiceStack service implementations

MyApp.Tests/                   # .NET tests (NUnit)
├── TestApp.cs                 # Runs the real App in-memory for tests
├── BookingsTests.cs           # Example API integration tests
└── MigrationTasks.cs          # Migration task runner

config/
└── deploy.yml                 # Kamal deployment settings
.github/
└── workflows/
    ├── build.yml              # CI build and test
    ├── build-container.yml    # Container image build
    └── release.yml            # Production deployment with Kamal
```

### Database Architecture

<!-- sync:database -->
**Dual ORM Strategy:**
- **OrmLite**: All application data (faster, simpler, typed POCO ORM)
- **Entity Framework Core**: ASP.NET Core Identity tables only (Users, Roles, etc.)

Both use the same SQLite database by default (`App_Data/app.db`). Connection string in `appsettings.json`.
<!-- /sync:database -->

<!-- sync:migration-files -->
**Migration Files:**
- `MyApp/Migrations/20240301000000_CreateIdentitySchema.cs` - EF Core migration for Identity
- `MyApp/Migrations/Migration1000.cs` - OrmLite migration for app tables (e.g., Booking)

Run `npm run migrate` to execute both. The App only runs them by itself when the database is empty. For changes to Identity tables use `dotnet ef migrations add <Name>` in `MyApp`.
<!-- /sync:migration-files -->

### Authentication Flow

<!-- sync:auth-flow -->
1. ASP.NET Core Identity handles user registration/login via Razor Pages at `/Identity/*` routes
2. ServiceStack AuthFeature integrates with Identity via `IdentityAuth.For<ApplicationUser>()` in [Configure.Auth.cs](MyApp/Configure.Auth.cs)
3. Custom claims added via `AdditionalUserClaimsPrincipalFactory` and `CustomUserSession`
<!-- /sync:auth-flow -->
4. ServiceStack APIs use `[ValidateIsAuthenticated]` and `[ValidateHasRole]` attributes for authorization (see [Bookings.cs](MyApp.ServiceModel/Bookings.cs))

### Routing

<!-- sync:routing -->
- `/api/*` → ServiceStack APIs
- `/Identity/*` → ASP.NET Core Identity Razor Pages, styled with `MyApp/tailwind.input.css`
- `/ui/*` → API Explorer
- `/admin-ui/*` → Admin UI for users and database (requires Admin role)
- `/up` → Health check
<!-- /sync:routing -->
- All other routes → Angular SPA

<!-- sync:background-jobs -->
### Background Jobs

Configured in [Configure.BackgroundJobs.cs](MyApp/Configure.BackgroundJobs.cs). See the [servicestack-jobs](.claude/skills/servicestack-jobs/SKILL.md) skill.
<!-- /sync:background-jobs -->

<!-- sync:deployment -->
## Deployment

GitHub Actions workflows in `.github/workflows/` uses [Kamal for Deployments](https://react-templates.net/docs/deployments):
- `build.yml` - CI build and test
- `build-container.yml` - Docker image build
- `release.yml` - Kamal deployment to production

Configure `KAMAL_DEPLOY_HOST` in GitHub secrets for your hostname. Kamal config in `config/deploy.yml` derives service names from repository name.
<!-- /sync:deployment -->
