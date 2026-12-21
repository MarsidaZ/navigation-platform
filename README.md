# Navigation Platform

Milestone 02 adds authentication, persistent sessions and account administration
to the .NET 10 foundation. Journey and reward processing are still pending.

## Local setup

Use Docker Desktop with Linux containers or Docker Engine with Compose v2+.
From the repository root, generate local credentials once in PowerShell:

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\docker\Initialize-Environment.ps1
```

The script refuses to replace an existing `.env`. If upgrading a Milestone 01
environment, run the following command once to append only the four new settings.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\docker\Initialize-Environment.ps1 -AddIdentity
```

On Linux or macOS use PowerShell 7 with `pwsh -File ./docker/Initialize-Environment.ps1`.
The script creates random passwords, an internal service key and a Base64
PKCS#8 RSA signing key. Keep this file private. The seed account uses
`IDENTITY_ADMIN_EMAIL` and `IDENTITY_ADMIN_PASSWORD` on first startup.
The seed never resets an existing account's password or grants it admin rights.
Compose reads shell variables before the file. Avoid conflicting exports.
The initial credentials are stored in the database and broker volumes.
Editing the file later does not rotate passwords in existing volumes.

Start the stack:

```sh
docker compose up
```

For a detached rebuild with readiness checks, use
`docker compose up -d --build --wait --wait-timeout 150`. Inspect services with
`docker compose ps`. Stop them with `docker compose down` to keep the named volumes.
The gateway listens on loopback. Change `GATEWAY_PORT` in `.env` if 8080 is
occupied. For local database inspection use `127.0.0.1:5433`, database
`identity_db`, role `identity_app` and the corresponding local password.
Inside Compose, Identity connects to `postgres:5432`. Run one Identity instance
during startup to apply migrations and seed roles. Use the rebuild command
above when upgrading an existing stack.

| URL | Expected response |
| --- | --- |
| [Gateway liveness](http://127.0.0.1:8080/healthz) | 200 while the process is responding |
| [Gateway readiness](http://127.0.0.1:8080/readyz) | 200 when both API health probes succeed, otherwise 503 |
| `/internal/sessions/validate` | 404 at the gateway |

## Identity API

Send JSON to the gateway. Store credentials and tokens outside source control.
Use local HTTP only for this isolated demo. Deploy behind HTTPS in production.

| Request | Input and expected behavior |
| --- | --- |
| POST /api/auth/register | `email`, `password`. Returns 201 with `userId`, 400 for invalid input or 409 for a duplicate email. |
| POST /api/auth/login | Same fields. Returns 200 with `accessToken` and `expiresAt`, 401 for invalid credentials, 403 for a blocked account with valid credentials or 429 after five requests per IP in a one-minute window. |
| POST /api/auth/logout | Send `Authorization: Bearer <accessToken>`. Returns 204 and revokes only this session. Reusing the token returns 401. |
| PATCH /admin/users/{id}/status | Send the administrator's bearer token and a JSON object with a `status` field set to `Active`, `Suspended` or `Deactivated`. Returns 204 on success. |

Passwords require 12–256 characters, upper and lower case, a digit and a
non-alphanumeric character. New accounts always start active with role User.
Tokens expire after 15 minutes. Sign in again after expiration.

To try revocation, register and log in a user, then log in as the seed admin.
Suspend the new user and call logout using the user's original token (401).
Reactivate the user and confirm the original token still fails. A new login
should succeed. Inspect `UserStatusAudits` and `OutboxMessages` in
`identity_db`. The event publisher is planned for Milestone 05.

## Build and test

Install the SDK specified in `global.json` (10.0.401). Run from the repository root:

```sh
dotnet restore NavigationPlatform.slnx
dotnet build NavigationPlatform.slnx --configuration Release --no-restore
dotnet test NavigationPlatform.slnx --configuration Release --no-build
```

Tests inspect project references and launch ASP.NET Core hosts on temporary
loopback ports. Integration tests require a running Docker Engine. Testcontainers
starts an isolated PostgreSQL 17 instance with ephemeral credentials. The local
Compose database is never used for those tests. GitHub Actions runs the same
three commands. To check migration drift from the repository root, run

```sh
dotnet tool restore
dotnet ef migrations has-pending-model-changes --project src/Identity/Navigation.Identity.Infrastructure --startup-project src/Identity/Navigation.Identity.Api --configuration Release --no-build
```

See [architecture decisions](docs/decisions.md) for the dependency rules,
startup order, routing and planned integration boundaries.
