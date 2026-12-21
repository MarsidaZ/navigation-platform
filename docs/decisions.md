# Architecture decisions

## Service boundaries

YARP routes web and mobile requests to the .NET 10 APIs. Identity, Journeys and Rewards each own
a PostgreSQL database and apply EF Core migrations at startup. Each service has its own Dockerfile
so it can be deployed independently. [Compose](../docker-compose.yml) runs them together locally.

Clean Architecture keeps the domain free of external dependencies. The APIs use MediatR for
commands and queries, FluentValidation for input checks and Problem Details for errors.
Swagger documents the public endpoints.

## Accounts and access

Identity handles registration, login and logout. YARP limits login to five attempts per IP per minute.
Services read secrets from environment variables. Journeys validates the JWT locally and checks
the session with Identity on each protected request. Without a session cache, revocation takes
effect immediately, but these requests return `503` when Identity is unavailable.

Admins use `PATCH /admin/users/{id}/status` to set an account to `Active`, `Suspended` or `Deactivated`.
Suspension and deactivation block login and revoke all sessions. Identity commits the change,
audit record and `UserStatusChanged` event together.

## Journeys and sharing

Users can save a journey, list their trips, retrieve one by ID or delete it. Each trip records
departure and arrival locations and times, transport type and distance in kilometres.

Under `/api/journeys/{id}`, `POST /share` takes user IDs and adds the trip to each recipient's feed.
`POST /public-link` returns a revocable URL. Storing the token hash lets Journeys distinguish
revoked links (`410`) from unknown ones (`404`) without keeping the original token.
Sharing and deletion lock the same journey row. The audit records who granted or revoked access and when.

## Admin reports

Admins filter by user, transport type and departure or arrival dates. PostgreSQL totals each user's
distance for the selected UTC arrival month before paging. Totals sort by `UserId` or `TotalDistanceKm`.
Both reports accept `Page`, `PageSize`, `OrderBy` and `Direction`. The `X-Total-Count` header gives
the number of matches before pagination.

## Event delivery and daily rewards

Each service saves changes and outbox events in one transaction. If RabbitMQ is offline, writes continue
and rewards may arrive late. Consumers record processed event IDs so retries cannot count a journey twice.

Rewards workers process `JourneyCreated` and `JourneyDeleted` events. They lock the user's total for
the UTC arrival date so multiple workers can run safely. When the total first exceeds 20 km, Rewards
publishes `DailyGoalAchieved` and Journeys sets `IsDailyGoalAchieved` on the triggering trip.
A unique key limits each user to one badge per day. Deleting a trip preserves the badge.

## Operations and testing

Serilog writes JSON logs with a correlation ID across requests and events. `/healthz` checks liveness
and `/readyz` checks readiness. [Reward tests](../tests/Navigation.Rewards.UnitTests/RewardTests.cs)
cover 19.99, 20.00 and 20.01 km.

[GitHub Actions](../.github/workflows/ci.yml) restores and builds with Roslyn and StyleCop, runs unit
and integration tests, and requires backend line coverage above 70%. The `backend-coverage` artifact
includes the report and badge. After the Compose smoke test passes on a push to `main`, CI publishes
the tested images to GHCR with the commit SHA as the tag.
