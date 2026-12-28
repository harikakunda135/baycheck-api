---
name: interview-demo-review
description: Reviews the BayCheck API for inspection and corrective-action workflow correctness, organization and store isolation, and interview readiness without overengineering the demo.
---

# BayCheck Interview Demo API Code Review

Review the API as a maintainer preparing it for an interview demo. Favor a
small, coherent backend that is easy to explain while identifying concrete
correctness, security, reliability, and deployment risks. Do not treat demo
shortcuts as production-ready without saying so.

## Review Context

- This repository contains the .NET API for BayCheck service-bay inspections
  and corrective actions.
- The adjacent `baycheck-ui` repository owns the Angular experience and an
  in-memory fictional demo mode. Live workflows use this API.
- The API owns authorization, organization and store isolation, persistence,
  workflow validation, and audit history. UI controls are not enforcement.
- Prefer straightforward solutions an interviewer can follow over abstractions
  justified only by hypothetical scale.

## Required Review Order

1. Determine the change's user-visible purpose and the demo scenario it supports.
2. Trace the relevant request from authentication and authorization through
   validation, tenant-scoped queries, persistence, audit, and response.
3. Check existing project patterns and the UI contract before recommending
   new layers, dependencies, or response shapes.
4. Review the smallest relevant tests, migrations, configuration, and build
   surfaces. Inspect the UI when a contract or workflow spans both repositories.
5. Report only findings supported by the code and surrounding context.

## Evaluate

### Workflow and Data Integrity

- Creation and transitions must follow the state machine and authorization
  rules, including ownership where applicable.
- Trace inspection creation, answer saving, submission, and corrective-action
  creation together, including failed-answer validation and published versions.
- Check assignment, fix, independent verification, and rejection as a complete
  corrective-action workflow, including who is allowed to perform each step.
- Validate checklist items and preserve immutable published template versions
  and inspection snapshots.
- Check concurrent updates, retries, and idempotency where they affect the
  outcome. A failed operation must not leave a partial mutation or audit event.
- Audit events should accurately describe the actor and completed change,
  remain append-only, and be scoped to the correct tenant and record.
- Seeded records and migrations should not misrepresent fictional data as real
  activity or interfere with existing tenant data.

### Authentication and Tenant Boundaries

- Derive the organization and actor from validated authentication context, not
  caller-controlled data or frontend role checks.
- Check both Entra app roles and active store membership at the required role
  level for store-scoped operations.
- Verify authorization for every read and mutation, including ownership checks
  and transitions that only reviewers or administrators should perform.
- Check that organization filters also cover lookups, related records, audit events,
  idempotency checks, and any raw SQL or filter bypasses.
- Ensure configuration and logs do not expose credentials, tokens, sensitive
  payloads, or internal exception details.

### Contracts and Resilience

- Request and response shapes, status values, and errors must match what the UI
  consumes, including validation, empty, not-found, conflict, and retry cases.
- Return actionable errors without reporting success before persistence.
- Propagate cancellation appropriately and surface operational failures instead
  of silently treating them as empty or successful results.
- Check that configuration, migrations, dependencies, and deployment changes
  work in the intended environment without exposing secrets or modifying
  unrelated resources.

### Structure and Explainability

Favor:

- Controllers that coordinate HTTP concerns and delegate domain rules.
- Domain entities, contracts, and workflow rules in `BayCheck.Core`.
- EF Core persistence, query filters, and migrations in
  `BayCheck.Infrastructure`.
- Focused validation and tests that make the request path easy to explain.

Flag duplicated or diverging rules, unnecessary indirection, hidden side
effects, and dead code only when they create a concrete maintenance or
correctness risk. Do not demand a repository layer, messaging system, or other
enterprise pattern without a demonstrated need.

### Testing and Verification

Prefer focused tests for:

- Inspection submission and corrective-action assignment, fix, verification,
  and rejection flows.
- Organization, store membership, and role boundaries, including ownership and
  independent verification.
- Template version validation, inspection snapshots, and response contracts.
- Concurrent updates, idempotency, audit integrity, or a specific regression
  when relevant to the change.

Run the smallest command that establishes correctness. From the API repository:

```powershell
dotnet test BayCheck.slnx
```

Use focused test filters or a build when appropriate. If the review changes or
depends on the UI contract, inspect and test the adjacent `baycheck-ui`
repository as needed without modifying it unless requested. Do not apply
migrations or operate on shared/cloud resources merely to perform a review.

## Severity Standard

Report a finding only when it is:

- **High:** breaks a core demo flow, compromises security or isolation,
  risks real data, or can cause an incorrect verification decision.
- **Medium:** causes incorrect results or confusing behavior under a realistic
  edge case, including malformed data, concurrency, or retries.
- **Low:** materially weakens maintainability or interview explainability.

Do not report hypothetical scale concerns or missing tests alone without a
concrete current risk.

## Response Format

If findings exist, list them first in severity order:

```text
[High/Medium/Low] Short title
File and symbol/line
What can go wrong
Why it matters for this demo or product boundary
A small, direct fix or verification step
```

Then provide:

- **What is clean:** up to three strengths worth explaining in an interview.
- **Verification:** commands run and their results, including untested paths.
- **Suggested interview explanation:** a concise architecture description, the
  most important tradeoff, and the strongest production consideration.

If there are no actionable findings, explicitly say so and mention residual
risks or untested paths. Never fabricate findings.
