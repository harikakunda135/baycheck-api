# BayCheck API

BayCheck is a .NET 10 API for dealership service-bay safety inspections,
corrective actions, store-level authorization, and immutable audit history.

## Features

- Microsoft Entra ID authentication with BayCheck app roles
- Organization isolation from the signed `tid` claim
- Database-backed store membership authorization
- Immutable template versions and ordered inspection items
- Mobile checklist submission with atomic corrective-action creation
- Assign, fix, independently verify, and reject workflows
- Append-only audit events and row-version concurrency
- Store dashboard and overdue-action queries

## Requirements

- .NET 10 SDK
- SQL Server or Azure SQL
- A Microsoft Entra tenant, API app registration, SPA app registration, and
  assigned BayCheck app roles

## Verify

```powershell
dotnet restore BayCheck.slnx
dotnet build BayCheck.slnx --no-restore
dotnet test BayCheck.slnx --no-build
dotnet format BayCheck.slnx --verify-no-changes --no-restore
```

## Run locally

Use a dedicated development database and configure no real secrets in committed
files:

```powershell
$env:Authentication__Authority = 'https://login.microsoftonline.com/<TENANT_ID>/v2.0'
$env:Authentication__Audience = '<API_APPLICATION_ID>'
$env:ConnectionStrings__DefaultConnection = '<SQL_SERVER_CONNECTION_STRING>'
$env:Cors__AllowedOrigins__0 = 'http://localhost:4200'
```

Apply the fresh BayCheck migration:

```powershell
dotnet ef database update `
  --project src\BayCheck.Infrastructure `
  --startup-project src\BayCheck.Api
```

Start the API:

```powershell
dotnet run --project src\BayCheck.Api --launch-profile https
```

The HTTPS profile listens on `https://localhost:7273`. `/healthz` checks database
connectivity. Live users need both an Entra app role and an active
`StoreMembership` before they can access store data.

## API surface

| Area | Representative endpoints |
| --- | --- |
| Identity/access | `GET /api/me`, `GET /api/stores` |
| Administration | `POST /api/admin/stores`, store membership upsert |
| Templates | List, create versions, and publish immutable versions |
| Inspections | Create/save/submit inspection and read audit |
| Corrective actions | List/detail, assign, fix, verify, reject, and read audit |
| Dashboard | Store summary and overdue corrective actions |

## Deployment

`infra/` references the existing shared resource group, App Service Plan, and SQL
logical server. It creates only BayCheck-specific Web App and Basic database
resources. `infra/interview/` creates an independently destroyable interview
environment.

The pipeline expects a variable group named `baycheck-demo` with:

- `azureSubscriptionId`, `azureTenantId`
- `apiApplicationId`
- `TF_PREFIX` and `TF_ENV` for shared WorkLedger resources
- `TF_LOCATION`, `TF_STATE_STORAGE_ACCOUNT`
- `SQL_ADMIN_LOGIN`, `SQL_ADMIN_PASSWORD`
- `ALLOWED_ORIGINS`
- `AZURE_SERVICE_CONNECTION`

`TF_PREFIX` identifies shared resources; BayCheck application resources always
use the separate `baycheck` prefix and a separate Terraform state key. Review
the plan and resource names before enabling apply. The `destroyInterview`
pipeline parameter only targets the interview database and Web App.

## Project structure

```text
src/BayCheck.Api/             HTTP endpoints, authentication, and middleware
src/BayCheck.Core/            Entities, contracts, and workflow rules
src/BayCheck.Infrastructure/  EF Core context and fresh BayCheck migrations
tests/BayCheck.Tests/         Focused domain and authorization tests
infra/                       Shared-resource-safe Azure infrastructure
pipelines/                   Build, migration, deploy, and teardown pipeline
```
