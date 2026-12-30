# BayCheck API

BayCheck is a .NET 10 API for dealership service-bay safety inspections,
corrective actions, store-level authorization, and append-only audit history.

## Features

- Microsoft Entra ID authentication with BayCheck app roles
- Organization isolation from the signed `tid` claim
- Database-backed store membership authorization
- Immutable template versions and ordered inspection items
- Mobile checklist submission with atomic corrective-action creation
- Assign, fix, independently verify, and reject workflows
- Append-only audit events and row-version concurrency
- Store dashboard and overdue-action queries

Failure-note requirements are enforced per template item. File evidence upload
and retrieval are not implemented; the API rejects new evidence-required
checklists and prevents inspections from using legacy versions that require it.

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

The demo-seed migration source has been removed. A fresh database receives the
schema but no demo store, memberships, templates, inspections, or corrective
actions. Databases that already applied the seed retain their existing demo
rows and migration history; removing the source file does not delete them.
Create demo data separately and explicitly if a fresh live-demo database needs
it. Entra app roles must still be assigned separately.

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
| Identity/access | `GET /api/me`, `GET /api/stores`, manager-only store members |
| Administration | `POST /api/admin/stores`, store membership upsert |
| Templates | List, create or edit draft checklist items, and publish immutable versions |
| Inspections | Create/save/submit inspection and read audit |
| Corrective actions | List/detail, assign, fix, verify, reject, and read audit |
| Dashboard | Store summary and overdue corrective actions |

Draft edits require the version's current row version. The template name and
description can be changed while it has only one draft version. Reload after a
conflict; published and retired versions cannot be edited. Inspection answers
use their published template item's response type, including for existing
drafts, so pass/fail-only items cannot be marked not applicable.
Saving inspection answers requires the `rowVersion` from the last inspection
response. Conflicts return `409` and require reloading the inspection. Existing
clients must send this new field; coordinate UI and API deployment.

## Known limitations

- SQL Server-backed integration tests are still needed to verify row-version
  concurrency and transactional rollback against the deployed provider.
- Updating a membership for an existing user also sets that user's `IsActive`
  flag to true. User reactivation should be a separate, explicit operation.
- The API uses SQL administrator credentials from Terraform configuration.
  Replace these with a least-privileged database identity before production.
- Authorization checks the tenant and app-role claims but does not require a
  delegated API scope. Require the configured scope if app-only tokens should
  not access the API.

## Deployment

`infra/` references the existing shared resource group, App Service Plan, and SQL
logical server. It manages the BayCheck API Web App and Basic database. There is
one BayCheck environment; demo branches do not provision separate environments.

The pipeline expects a variable group named `baycheck-demo` with:

- `azureSubscriptionId`, `azureTenantId`
- `apiApplicationId`
- `TF_PREFIX` and `TF_ENV` for shared WorkLedger resources
- `TF_STATE_STORAGE_ACCOUNT`
- `SQL_ADMIN_LOGIN`, `SQL_ADMIN_PASSWORD`
- `ALLOWED_ORIGINS`
- `AZURE_SERVICE_CONNECTION`

`TF_PREFIX` identifies shared resources; BayCheck application resources use the
separate `baycheck` prefix and `baycheck-<TF_ENV>.tfstate` state key. The
existing state resource group, account, and `tfstate` container must already
exist. This pipeline does not bootstrap or manage them.

The pipeline uses a workload-identity-federated Azure service connection. Its
identity must be authorized for the shared resources, BayCheck resources, and
state backend. The backend currently obtains an account key; restrict access
accordingly. Authorize the variable group and service connection for this
pipeline.

Pushes to `main` run build and tests only. For Azure operations, manually run the
pipeline on `main` and choose `operation`:

- `plan`: build and show a Terraform plan without applying it.
- `deploy`: build, plan and apply, run database migrations, then deploy the API.
  Run `plan` and review it first; `deploy` creates a new plan and applies it in
  the same run. Plans containing deletions or replacements are rejected.
- `destroy`: enter `DESTROY-BAYCHECK-API` in `destroyConfirmation`. This
  permanently deletes the BayCheck API Web App and its database, including all
  database data. It does not delete the UI; run the UI teardown separately.

Destroy is available only for manual runs on `main`, checks the selected
BayCheck state and resource IDs, and refuses a missing or unexpected state.
The shared SQL server, App Service Plan, resource groups, state account, and
state blob are retained; they can still incur charges. The state backend,
pipeline logs, and Azure SQL backup retention may still contain sensitive data
after database deletion. Back up anything needed before teardown. Terraform
only deletes resources it manages in the selected state; separately created
resources require separate cleanup.

Restrict who can queue these operations and authorize the service connection;
the confirmation text is not an approval or access-control boundary. Review
plans and permissions before the first deployment. No cloud deployment or
teardown has been verified by the local tests.

## Project structure

```text
src/BayCheck.Api/             HTTP endpoints, authentication, and middleware
src/BayCheck.Core/            Entities, contracts, and workflow rules
src/BayCheck.Infrastructure/  EF Core context and fresh BayCheck migrations
tests/BayCheck.Tests/         Focused domain and authorization tests
infra/                       API/database infrastructure and optional state bootstrap
pipelines/                   Build, migration, deploy, and teardown pipeline
```
