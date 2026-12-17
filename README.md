# Navigation Platform

Milestone 01 provides a .NET 10 solution, four runnable hosts, an isolated local
PostgreSQL setup and RabbitMQ. Only health endpoints are implemented. Business
routes are reserved at the gateway and currently return 404.

## Local setup

Use Docker Desktop with Linux containers or Docker Engine with Compose v2+.
From the repository root, generate local credentials once in PowerShell:

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\docker\Initialize-Environment.ps1
```

The script refuses to replace an existing `.env`. Alternatively, copy
`.env.example` to `.env` and fill every password with a different random value
(for example, 32 random bytes encoded as Base64). Keep this file private.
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
Only the gateway publishes a port, on loopback. Change `GATEWAY_PORT` in
`.env` if 8080 is occupied.

| URL | Expected response |
| --- | --- |
| [Gateway liveness](http://127.0.0.1:8080/healthz) | 200 while the process is responding |
| [Gateway readiness](http://127.0.0.1:8080/readyz) | 200 when both API health probes succeed, otherwise 503 |
| `/internal/sessions` | 404 at the gateway |

## Build and test

Install the SDK specified in `global.json` (10.0.401). Run from the repository root:

```sh
dotnet restore NavigationPlatform.slnx
dotnet build NavigationPlatform.slnx --configuration Release --no-restore
dotnet test NavigationPlatform.slnx --configuration Release --no-build
```

The tests inspect project references and launch ASP.NET Core hosts on temporary
loopback ports. They require the source tree and run independently of Docker.
The initial GitHub Actions workflow runs the same three commands.
Database and broker checks are currently performed separately with Compose.

See [architecture decisions](docs/decisions.md) for the dependency rules,
startup order, routing and planned integration boundaries.
