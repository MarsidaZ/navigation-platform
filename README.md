# Navigation Platform

Navigation Platform is a .NET 10 backend for recording and sharing journeys.
Users can share trips directly or through revocable public links. Administrators
can filter journeys, view monthly distances per user and manage account status.

## Run locally

With Docker Compose v2 installed, run this in PowerShell from the repository root.
It generates local credentials only if `.env` is missing, then starts the stack.

```powershell
if (-not (Test-Path .env)) { ./docker/Initialize-Environment.ps1 }; docker compose up
```

Once `.env` exists, use the command below. EF Core applies migrations automatically on startup.

```sh
docker compose up
```

Register and log in through [Identity Swagger](http://127.0.0.1:8080/swagger/identity/index.html).
In [Journeys Swagger](http://127.0.0.1:8080/swagger/journeys/index.html), select **Authorize**
and paste the `accessToken`. The initial admin credentials are in `.env`.

## Postman

Import the [Navigation Platform collection](postman/Navigation%20Platform.postman_collection.json).
Set `authEmail` and `authPassword` locally in the collection variables. Under
**Authentication**, run **Register New User** and **Login** to save the access token.
For admin requests, set `adminEmail` and `adminPassword` from `.env` and run **Login Admin** first.

## Architecture

![Service architecture](docs/architecture.svg)

Identity, Journeys and Rewards follow Clean Architecture. Each service
owns a separate PostgreSQL database.

Journeys checks sessions with Identity so logout takes effect immediately.
Rewards runs in the background, so saving a trip doesn't have to wait for
the badge calculation. See [Architecture decisions and trade-offs](docs/decisions.md).

## Tests

Run `dotnet test NavigationPlatform.slnx` with Docker running and the
[required .NET SDK](global.json) installed.
The `backend-coverage` artifact in GitHub Actions contains the test report and coverage badge.
