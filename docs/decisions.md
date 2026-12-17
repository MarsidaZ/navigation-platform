# Architecture decisions

## Foundation in place

One .NET 10 solution contains 18 projects. Each business service owns its
domain and deployment. This lets reward processing scale independently at the
cost of network calls, more operational work and eventual consistency.

| Project or layer | Responsibility | Direct project references |
| --- | --- | --- |
| Navigation.Gateway | Public HTTP entry point, YARP configuration and API probes | None |
| Navigation.Contracts | Reserved for versioned integration DTOs and event metadata | None |
| Domain (per service) | Business rules, with only the .NET base libraries at runtime | None |
| Application (per service) | Use cases and ports | Own Domain, Contracts |
| Infrastructure (per service) | Persistence and messaging adapters | Own Domain and Application, Contracts |
| Identity.Api, Journeys.Api, Rewards.Worker | Composition roots for their own service | Own Application and Infrastructure |
| UnitTests (per service) | Layer boundary tests, later domain and use case tests | Own Domain and Application |
| IntegrationTests | HTTP host and routing tests | Four hosts, Contracts |

The three services are Identity, Journeys and Rewards. Each has its own four
layers. The worker uses the Web SDK for health endpoints only. The class
libraries are intentionally empty at this stage. Cross-service project references,
shared entities, shared database contexts and runtime dependencies in Domain
are outside these boundaries.

The SDK is pinned in global.json. Directory.Build.props enables nullable
analysis, Roslyn and code style checks. Directory.Packages.props centrally
pins YARP, xUnit, the test SDK and runner, ASP.NET Core testing and the
build-only StyleCop analyzer. The repository restores from nuget.org.
The four multi-stage Dockerfiles use digest-pinned base images and run as
the unprivileged application user. Refresh the digests when upgrading images.

## Local startup and health

1. Compose starts PostgreSQL 17 and RabbitMQ. PostgreSQL runs the initialization
   script on the first start of an empty volume. The broker has a stable hostname
   and its own volume. Neither service publishes host ports.
2. Identity, Journeys and Rewards start once PostgreSQL is healthy and the
   broker container has started. Broker readiness does not block HTTP startup.
3. The gateway waits for the two APIs to be ready. YARP forwards only the
   configured path prefixes and preserves paths. The worker has no public route.
4. Compose checks each host via /readyz and also checks PostgreSQL and RabbitMQ
   independently. The gateway checks both downstream /readyz endpoints.
   Each service host currently reports its own availability. Its health result
   does not yet attest to a database connection, schema or consumer.

| Destination | Allowed gateway prefixes |
| --- | --- |
| Identity | /api/auth, /admin/users |
| Journeys | /api/journeys, /api/public/journeys, /admin/journeys, /admin/statistics |

All hosts expose /healthz independently of downstream services. The gateway
returns 503 on /readyz when either API fails its probe. A failed readiness
check alone does not remove a YARP destination from routing.

## Storage boundaries

| Service | Database | Owner |
| --- | --- | --- |
| Identity | identity_db | identity_app |
| Journeys | journey_db | journeys_app |
| Rewards | rewards_db | rewards_app |

The local PostgreSQL instance hosts three logical databases. The initialization
script revokes PUBLIC access to each application database and grants CONNECT
to its designated role. Each service owner can manage its own schema. The
PostgreSQL bootstrap account is reserved for administration. This arrangement
isolates data permissions while sharing the instance's failure domain.
No credentials are passed to the application hosts until they need them.
The local setup uses environment variables, which are visible to Docker
administrators. Keep .env private and use a secret manager for production.

## Accepted direction for later milestones

- Add EF Core contexts and migrations inside each Infrastructure project
  alongside the entities. Use the corresponding host as the EF startup project
  with a private design-time dependency. Coordinate startup migrations per database.
- Identity will issue JWTs backed by revocable sessions. Journeys will validate
  sessions and recipients over authenticated internal HTTP. Protected requests
  must fail closed if Identity cannot validate them. Enforce roles in the APIs.
- Keep sharing and monthly statistics in Journeys. Protect public link tokens
  from logging and caching before enabling public sharing.
- Use RabbitMQ for durable asynchronous routing. The workflow needs delivery
  and retries without an event log for replay. Map domain changes to integration
  events in a transactional outbox. Consumers must handle redelivery, record
  processed events transactionally and acknowledge after commit. A broker
  interruption should degrade publishing while allowing safe outbox writes.
- Rewards will serialize updates per user and UTC arrival date in PostgreSQL.
  Crossing 20 km strictly earns one badge per day. Return DailyGoalAchieved to
  Journeys to mark the triggering journey. Handle late and duplicate deletions.
- Add validation, in-process dispatch after license review, JSON logs,
  correlation IDs, login rate limits and Swagger with the relevant features.
  Later CI gates include real database and broker tests, measured backend
  coverage above 70%, Compose smoke tests and commit-tagged images on trusted
  branches. Caching remains optional.
