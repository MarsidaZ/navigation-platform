# Architecture decisions

## Foundation in place

One .NET 10 solution contains 18 projects. Each business service owns its
domain and deployment. This lets reward processing scale independently at the
cost of network calls, more operational work and eventual consistency.

| Project or layer | Responsibility | Direct project references |
| --- | --- | --- |
| Navigation.Gateway | Public HTTP entry point, login rate limiting, YARP and API probes | None |
| Navigation.Contracts | Versioned event envelope, UserStatusChanged and internal check DTOs | None |
| Domain (per service) | Business rules, with only the .NET base libraries at runtime | None |
| Application (per service) | Use cases and ports | Own Domain, Contracts |
| Infrastructure (per service) | Persistence and messaging adapters | Own Domain and Application, Contracts |
| Identity.Api, Journeys.Api, Rewards.Worker | Composition roots for their own service | Own Application and Infrastructure |
| UnitTests (per service) | Layer boundary tests, later domain and use case tests | Own Domain and Application |
| IntegrationTests | HTTP host and routing tests | Four hosts, Contracts |

The three services are Identity, Journeys and Rewards. Each has its own four
layers. The worker uses the Web SDK for health endpoints only. The Journeys
and Rewards class libraries are reserved for later milestones. Cross-service project references,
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
   and its own volume. PostgreSQL publishes 127.0.0.1:5433 for local inspection.
2. Identity, Journeys and Rewards start once PostgreSQL is healthy and the
   broker container has started. Broker readiness does not block HTTP startup.
3. The gateway waits for the two APIs to be ready. YARP forwards only the
   configured path prefixes and preserves paths. The worker has no public route.
4. Compose checks each host via /readyz and also checks PostgreSQL and RabbitMQ
   independently. The gateway checks both downstream /readyz endpoints.
   Identity checks PostgreSQL connectivity and pending migrations. Journeys
   and Rewards currently report only their own availability.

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

## Identity and authentication

- ASP.NET Core Identity owns credentials and roles. Registration uses a
  server-assigned role and an explicit transaction. A unique normalized email
  index resolves registration races. A single startup instance runs the EF Core
  migration and seeds an administrator from environment settings. An existing
  non-admin account with that email prevents startup.
- Controllers dispatch account commands with MediatR 12.5.0, selected under its
  [original open-source license](https://mediatr.io/). Review support and
  license terms before upgrading. FluentValidation checks input shape. Identity
  enforces password rules and handles hashing. Npgsql implements EF Core storage.
  Microsoft.Bcl.Cryptography is pinned to a patched version to avoid an older
  transitive dependency. EF Design and the local tool manifest support migrations.
- Identity signs 15-minute RS256 JWTs. It validates the public key, allowed
  algorithm, issuer, audience, lifetime, subject and session. Protected requests
  read the session and current user status from PostgreSQL. That read allows
  immediate revocation across instances. There are no refresh tokens.
- Login and status updates serialize on the user row so a concurrent block
  cannot leave an active session. Blocking revokes all sessions. Reactivation
  never restores old sessions. Admin targets are protected. A repeated status
  is a no-op. The audit, account change, revocations and version 1 event envelope
  share one transaction. The envelope uses the request trace ID for correlation.
  Failed outbox writes roll back the whole transition.
- Only internal clients with the separate X-Service-Key header can POST to
  /internal/sessions/validate (userId, sessionId) and /internal/users/validate
  (userIds). Each returns a valid boolean field. The service compares fixed-size
  key digests in constant time. No internal route is published by YARP.
- The gateway uses a fixed one-minute window per connection IP with five login
  permits and no queue. It ignores untrusted forwarding headers. The counter is
  local to one gateway instance. A shared limit or edge enforcement would be
  needed at scale. NAT can group multiple users under one source address.
- Testcontainers provides an isolated PostgreSQL instance for HTTP integration
  tests, including simultaneous admin updates and a forced outbox failure.

## Accepted direction for later milestones

- Add service-owned EF Core contexts and migrations to Journeys and Rewards.
  Use their respective hosts as startup projects. Journeys will validate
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
- Add JSON logs, end-to-end correlation ID propagation and Swagger.
  Later CI gates include real database and broker tests, measured backend
  coverage above 70%, Compose smoke tests and commit-tagged images on trusted
  branches. Caching remains optional.
