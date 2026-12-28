# Authentication and authorization

Microsoft Entra ID authenticates callers. BayCheck then requires two independent
checks:

1. The access token has an appropriate BayCheck app role.
2. The signed Entra object ID has an active store membership with sufficient
   database role.

The signed `tid` claim determines the organization; the signed `oid` (or `sub`)
claim determines the actor.

## Reusing or separating registrations

For local development, the existing WorkLedger API and SPA registrations can be
reused temporarily if their API scope and redirect URIs are configured for
BayCheck. This shares role assignments and token audience with WorkLedger, so it
is only a development shortcut.

For a public or durable demo, create separate BayCheck API and SPA registrations.

## API roles

Add these app-role values to the API registration:

- `BayCheck.Technician`
- `BayCheck.Manager`
- `BayCheck.Admin`

Assign them to users/groups through the API Enterprise application.

The API policies check:

- Technician or above: inspect and read assigned stores
- Manager or above: assign, verify, or reject actions
- Admin: manage organization stores and templates

An Entra Admin role does not grant implicit store access. Store reads and
mutations still require an active database membership.

## Configure the API

```text
Authentication__Authority=https://login.microsoftonline.com/<TENANT_ID>/v2.0
Authentication__Audience=<API_APPLICATION_ID>
```

For v2 access tokens, the `aud` claim is normally the API client ID. The SPA
requests:

```text
api://<API_APPLICATION_ID>/access_as_user
```

## Store memberships

The API derives the organization and actor from validated claims. It does not
trust organization, store, or user identity supplied in a header or body.

An administrator creates a store and then upserts an active membership with:

- Entra object ID
- display name/email
- store-specific `Technician`, `Manager`, or `Admin` role

Removing or deactivating that membership immediately prevents the user from
reading that store's inspections, actions, attachments, audit data, or dashboard.

## Expected responses

- No/malformed token: `401 Unauthorized`
- Valid token without required Entra role: `403 Forbidden`
- Valid role without active store membership: `403` or hidden `404`
- Invalid workflow transition: `409 Conflict`
- Stale concurrency token: `409 Conflict`

## Demo boundary

The UI's explicitly selected demo mode is in-memory and does not send API calls
or bearer tokens. Live mode uses authorization-code + PKCE. Never commit a token,
client secret, database credential, or deployment token.
