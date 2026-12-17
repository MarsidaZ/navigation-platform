# Navigation Platform — Implementation Blueprint for Codex

**Assessment deadline:** 20 December 2026 (internal submission target). **Presentation preparation:** 21 December. **Interview:** 22 December, 15:30 (Tirana time).

This is the technical plan for the Lufthansa Navigation Platform candidate assignment. Keep the original assessment as the source of requirements. All additional product rules below are explicit design assumptions, not statements from Lufthansa. This document specifies a proposed architecture, not implemented or tested code.

## 1. Working agreement for Codex

- Work one milestone/branch at a time. Before editing, give a concise plan and list the files to create/change. Do not implement later milestones unless asked.
- Use C# and conventional, readable .NET code. No unnecessary frameworks, generic abstractions, base classes or patterns. Explain each new package, component, dependency and important method in Albanian; keep code, comments, commits and public README in English.
- Do not silently change architecture, DB schema, API contracts, event semantics, dependencies, coverage scope or security decisions. Propose changes and explain trade-offs first.
- Do not put business logic in controllers, use EF Core from Domain, share DbContexts between services, access another service's database, or make shared libraries depend on service internals.
- Inspect existing files and Git status before editing. Preserve user edits. Never reset/force-push, commit or push without my approval. No real secrets, sample secrets, outputs, binaries, local settings or personal data in Git.
- At each milestone: restore/build/test, report exact commands and actual results; explain execution flow from entry point to persistence/broker; list limitations and 3 interview questions in Albanian. Stop for review. Never report unrun tests as passed.
- Tests accompany features, not a final-only task. Add or update docs/decisions.md and README as decisions become implemented. Never claim a feature is complete until its acceptance criteria pass.
- Check assignment policies on permitted AI assistance and follow any such policy. I must be able to explain, debug and modify all submitted code independently.

## 2. Architecture decision

Use small **microservices** (preferred in brief), Clean Architecture within business services, one repository, one Docker Compose stack. No UI, Kubernetes, Redis, cloud deployment, event sourcing, or generic repository framework in baseline.

```mermaid
flowchart TD
    C[Swagger / HTTP client] --> G[Gateway - YARP]
    G --> I[Identity API]
    G --> J[Journey API]
    J -. Session and recipient validation via HTTP .-> I
    I --> ID[(identity_db)]
    J --> JD[(journey_db)]
    ID -. Reliable outbox publisher .-> MQ[RabbitMQ]
    JD -. Reliable outbox publisher .-> MQ
    MQ --> R[Rewards Worker]
    R --> RD[(rewards_db)]
    RD -. Reliable outbox publisher .-> MQ
    MQ --> J
```

| Process | Owns | Runs as |
|---|---|---|
| Gateway | HTTP routing, public entry point, correlation ID, login rate limit | ASP.NET Core / YARP |
| Identity | Users, credentials, roles, status, sessions, status audit, outbox | ASP.NET Core API |
| Journeys | Journey CRUD (no update), direct/public sharing, audit, admin queries, reward marker, outbox/inbox | ASP.NET Core API + hosted background services |
| Rewards | Daily total, journey projection/tombstones, badge, event deduplication, outbox | Independent worker host with minimal ASP.NET health endpoints; no public business API |

One PostgreSQL container hosts three logical databases with separate application credentials in local development. A service owns its schema and migrations; no cross-database foreign keys or joins. Use explicit HTTP contracts for immediate identity decisions; use RabbitMQ for asynchronous integration events. Only Gateway is exposed to the host by default; internal API routes never appear in public gateway routes. Gateway does not contain business logic.

Trade-offs: additional network dependencies, eventual consistency and more deployment complexity; these are justified by independent reward scaling, clear ownership, and the brief. This is a local candidate demonstration, not a highly available production cluster.

## 3. Technology choices

| Concern | Decision |
|---|---|
| Runtime | .NET 10 LTS, target net10.0; pin an installed supported 10.x SDK in global.json |
| APIs | ASP.NET Core controllers, ProblemDetails, OpenAPI/Swagger UI via Swashbuckle |
| Gateway | Yarp.ReverseProxy; explicit routes/clusters |
| Persistence | PostgreSQL 17 stable image; EF Core 10 + Npgsql EF provider 10; migrations per service |
| Auth | ASP.NET Core Identity password hashing and user/role management; JWT bearer + persistent sessions |
| Application messaging | MediatR (choose compatible version with licensing checked); use Commands/Queries/Handlers, no unnecessary pipeline frameworks |
| Validation | FluentValidation, integrated via explicit handler or MediatR validation behavior |
| Broker | RabbitMQ, durable exchange/queues + RabbitMQ.Client; confirm publication, manual acknowledgement |
| Background jobs | .NET BackgroundService (separate Reward host, hosted outbox publisher/consumers); no Hangfire, Quartz or external scheduler required |
| Reliability | Transactional outbox, inbox/dedup, retry/backoff, dead-letter queue, DB constraints and transactional locking |
| Logging | Serilog JSON, correlation ID forwarded in HTTP/events |
| Tests | xUnit, Moq only where useful, WebApplicationFactory and real PostgreSQL/RabbitMQ integration tests, Coverlet |
| Quality | Nullable, analyzers, StyleCop, .editorconfig, CI threshold >70% measured backend line coverage |
| Infrastructure | Dockerfiles per process, compose.yaml/docker-compose.yml, GH Actions and GHCR |
| Packages | Central package versions in Directory.Packages.props; resolve compatible pinned versions, record restore success; no floating versions |

Why RabbitMQ instead of Kafka: this is a work-queue/event-routing use case, without need for event-log replay or high-volume streaming; simpler operations and learning scope, explicitly allowed. Why BackgroundService: built into .NET, suited to consumers/publishers; no recurring calendar scheduling required. Hosted services are singleton; create an async DI scope for each unit of work, use a separate scoped DbContext per concurrent operation. Keep durable state out of process memory.

## 4. Solution structure and dependency rule

```text
NavigationPlatform/
  NavigationPlatform.sln (or .slnx, consistently used)
  global.json
  Directory.Build.props
  Directory.Packages.props
  .editorconfig
  .gitignore
  .env.example
  docker-compose.yml
  README.md
  docs/
    decisions.md
    architecture.svg
    API.http
  src/
    Gateway/Navigation.Gateway/
    Identity/
      Navigation.Identity.Domain/
      Navigation.Identity.Application/
      Navigation.Identity.Infrastructure/
      Navigation.Identity.Api/
    Journeys/
      Navigation.Journeys.Domain/
      Navigation.Journeys.Application/
      Navigation.Journeys.Infrastructure/
      Navigation.Journeys.Api/
    Rewards/
      Navigation.Rewards.Domain/
      Navigation.Rewards.Application/
      Navigation.Rewards.Infrastructure/
      Navigation.Rewards.Worker/
    BuildingBlocks/Navigation.Contracts/
  tests/
    Navigation.Identity.UnitTests/
    Navigation.Journeys.UnitTests/
    Navigation.Rewards.UnitTests/
    Navigation.IntegrationTests/
  .github/workflows/ci.yml
```

Each Domain project references only the .NET base libraries. Application references its Domain and contracts where required. Infrastructure references its Application/Domain and Contracts; implements persistence and messaging ports. API/Worker is the composition root and references Application/Infrastructure. No business project references any other service project directly. Contracts contains only stable integration DTOs and event metadata; not entities, repositories or DbContexts. Keep sharing/statistics inside Journeys.

Request flow: Controller -> MediatR command/query -> handler -> Domain methods + persistence abstraction -> EF Core implementation -> DB. Return explicit DTOs. Use narrow repositories or application ports only for real needs; no generic repository wrapping every EF method. Queries use direct projection through a defined read port, no premature ToList.

## 5. Data model — three service-owned databases

All IDs are GUID. Timestamps are UTC (DateTimeOffset normalized to UTC for PostgreSQL timestamptz); date-only value for CalendarDate. Distance: decimal, numeric(12,2), positive; reject input beyond two decimal places. IDs of users in Journey/Rewards are external references, not foreign keys.

| DB | Table / logical model | Important columns, constraints |
|---|---|---|
| Identity | ASP.NET Identity tables + ApplicationUser | Id, normalized unique email, password hash, status, roles; use Identity rather than custom password hashing |
| Identity | Sessions | Id, UserId FK, CreatedAt, ExpiresAt, RevokedAt; index UserId |
| Identity | UserStatusAudits | Id, UserId, ActorId, PreviousStatus, NewStatus, Timestamp |
| Identity | OutboxMessages | EventId PK, type, JSON payload, correlation ID, OccurredAt, PublishedAt nullable, attempts, next retry |
| Journeys | Journeys | Id, UserId, StartLocation, StartTime, ArrivalLocation, ArrivalTime, TransportationType, DistanceKm, IsDailyGoalAchieved, CreatedAt, DeletedAt |
| Journeys | JourneyShares | JourneyId FK, RecipientUserId, CreatedAt; unique(JourneyId, RecipientUserId), index RecipientUserId |
| Journeys | PublicLinks | Id, JourneyId FK, TokenHash unique, CreatedAt, RevokedAt; partial unique index JourneyId where RevokedAt IS NULL |
| Journeys | ShareAudits | Id, JourneyId, ActorId, RecipientUserId nullable (public links), Action, Timestamp; no raw token |
| Journeys | OutboxMessages + ProcessedEvents | as above; processed key (consumer, event ID) |
| Rewards | DailyTotals | UserId + CalendarDate composite PK, TotalDistanceKm |
| Rewards | JourneyProjections | JourneyId PK, UserId, CalendarDate, DistanceKm, IsDeleted; deletion tombstone even if create not seen |
| Rewards | DailyRewards | UserId + CalendarDate composite PK, TriggerJourneyId, AwardedAt |
| Rewards | ProcessedEvents + OutboxMessages | processed key (consumer, event ID); outbox as above |

Indexes: Journeys(UserId, ArrivalTime, Id), Journeys(ArrivalTime, Id), consider TransportationType combined with ArrivalTime for actual admin queries (document query rationale). Add DB check constraints for positive distance and arrival > start, unique constraints for one share, one active link, one reward/day. Ensure appropriate FK delete behavior and audit retention. No need to blindly index every column.

## 6. Functional contract and product decisions

All API responses use DTOs. Registration assigns User role and Active status server-side. IDs and reward marker are controlled by server. Mark journey soft-deleted and immediately deny future access; retain audits and badge history. History/statistics normally exclude deleted journeys. No Update Journey endpoint because it is not requested. Calendar day/month uses UTC arrival date, including a journey crossing midnight. Historical completed journeys allowed, future arrival rejected. Categories: Walking, Bicycle, Car, Bus, Train, Airplane, Other. Start/arrival may be the same location. Distances are supplied by the client, not GPS-calculated; no route validation beyond data rules.

| Method | Path | Key acceptance |
|---|---|---|
| POST | /api/auth/register | 201; unique normalized email, password policy |
| POST | /api/auth/login | 200 access token; bad credentials 401; valid credentials but inactive 403 with clear message; excessive attempts 429 |
| POST | /api/auth/logout | 204; revoke current session and reject subsequent protected use |
| POST | /api/journeys | 201; valid input/owner from identity; flag initially false; outbox persisted atomically |
| GET | /api/journeys | 200 own active journeys |
| GET | /api/journeys/{id} | 200 owner/shared recipient; otherwise 404 |
| DELETE | /api/journeys/{id} | 204 owner-only; soft delete, revoke active public link, deny direct sharing; persist deletion event |
| POST | /api/journeys/{id}/share | 200/204; list of active existing user IDs, no owner/self, no duplicate permission; audit actual changes |
| DELETE | /api/journeys/{id}/share/{userId} | 204; revoke permission and audit actual change |
| GET | /api/journeys/shared | 200 shared active journeys, read-only |
| POST | /api/journeys/{id}/public-link | 201; owner generates unique URL; atomically revoke earlier active link and audit |
| DELETE | /api/journeys/{id}/public-link | 204; revoke active link, audit |
| GET | /api/public/journeys/{token} | anonymous read only; valid 200, unknown 404, revoked/deleted 410 |
| GET | /admin/journeys | admin; user/type/start/arrival date ranges, Page/PageSize/OrderBy/Direction, X-Total-Count before pagination |
| GET | /admin/statistics/monthly | admin; Year/Month, pagination, OrderBy UserId or TotalDistanceKm, Direction; aggregate per user in SQL |
| PATCH | /admin/users/{id}/status | admin; Active/Suspended/Deactivated; status/audit/session revocation/outbox atomic |
| GET | /healthz, /readyz | liveness process; readiness required dependencies and DB migration state |

Internal endpoints (not gateway routes): Identity session verification + batch user existence/status validation, with service authentication. Return 404 for inaccessible journey IDs to avoid disclosure. Field validation 400, conflicts 409, unexpected errors 500 with safe ProblemDetails. Admin queries: Page >= 1, default size 20, max 100, whitelisted OrderBy, deterministic tie-breaker by Id/UserId; date-only filter ends use next day exclusive if date-only. Monthly pagination occurs after GROUP BY. Use AsNoTracking and DTO projection for reads.

Additional explicit assumptions: direct share is all-or-nothing and idempotent; already-existing shares don't create duplicate audit records. Public links persist revoked token hashes so 410 remains possible; one active link per journey, no scheduled expiration. Status change to same value is no-op; permit admin-managed reactivation unless brief is clarified. Protect last active admin or disallow changing admin accounts in this sample (choose latter and document, verify seeded admin). No friends graph required.

## 7. Authentication and authorization implementation

- Use Identity for registration and password verification. Seed demo administrator using environment variables; never hardcode a password.
- Identity issues short-lived JWT (15 minutes, signed with an asymmetric key; private key only at Identity, verification public key on both APIs); claims sub, role, sid, jti, iss, aud, exp. Validate signature, allowed algorithm, issuer, audience and lifetime. Do not include sensitive data.
- For baseline omit refresh tokens: re-login after expiry. Explicitly document this choice. Persist session with ID and expiration. Logout revokes current session. Admin status changes revoke relevant sessions when blocking account.
- Journey API verifies JWT then asks Identity's internal endpoint to check session ID, matching user and Active account per protected request. Identity validates its own protected requests locally. Private internal endpoints must authenticate calling service using a separate environment-provided secret, constant-time comparison; verify the relevant identity/session. Fail closed, return controlled 503 if Identity unavailable rather than accepting unchecked sessions. Do not claim fully stateless authentication; API instances store no local session state.
- Regular users can read their own/shared journey only; sharing does not grant delete/share rights. Admin endpoints require Admin role; authorization enforced in service/API, not just gateway.
- Generate public tokens using cryptographic randomness (32 bytes, base64url); store SHA-256 hash only, return token once, construct URL from configured public base URL, never accept arbitrary Host as trusted. Revocation must be race-safe; use unique partial index plus transaction with suitable lock or concurrency handling. Never log raw token, credentials, auth headers or URL containing token. Disable caching for public token responses (including 410) to ensure revocation takes effect. HTTPS for production; local HTTP only for isolated demo.
- Apply 5 login requests/minute/IP at public gateway; identity not directly exposed. Clearly document in-memory limiter is instance-local; distributed limit or edge gateway needed for multi-instance production. Trust forwarded client IP only from configured trusted proxies.

## 8. Event contracts and reward processing

All event envelopes: EventId (GUID), Type, Version=1, OccurredAt UTC, CorrelationId, Payload. Use durable topic exchange e.g. navigation.events, explicit bindings, durable named queues for each consuming service (including the status-event inspection queue). JSON contracts in Navigation.Contracts.

| Integration event | Producer | Consumer / effect |
|---|---|---|
| JourneyCreated | Journeys | Rewards: apply distance once |
| JourneyDeleted | Journeys | Rewards: remove active projection distance once; retain earned badge |
| DailyGoalAchieved | Rewards | Journeys: mark TriggerJourneyId true (including soft-deleted historical row if relevant) |
| UserStatusChanged | Identity | Publish as required; bind a durable status-event inspection queue for the demo; authentication must not depend on eventual delivery |

JourneyCreated/Deleted include JourneyId, UserId, normalized calendar date, DistanceKm. Reward event includes UserId, CalendarDate, TriggerJourneyId. UserStatusChanged includes user ID + old/new status + timestamp, no secrets.

Flow: REST POST -> persist Journey and outbox row in same SaveChanges transaction -> 201 -> outbox publisher -> RabbitMQ -> separate Rewards consumer -> transactional reward processing -> Rewards outbox -> RabbitMQ -> Journey consumer updates flag, idempotently. Initial POST may return false; GET eventually returns updated marker.

Rules: strict total >20.00 km. 19.99/20.00 false; 20.01 true. One reward per user/date. Badge awarded on first actual threshold crossing in serialized consumer processing order (not assumed chronological arrival order); a later historical journey can trigger for a past date. An earned badge remains historical after deletion. Events can arrive out of order: deletion received before create writes a tombstone; late creation skips it; creation processed before deletion may award historically, then deletion reduces total. Document eventual consistency and ordering policy.

Concurrency: atomic processed-event claim (unique key) and business update in one transaction. Serialize each user/day with PostgreSQL DailyTotals row: insert row if missing (ON CONFLICT DO NOTHING), lock correct row FOR UPDATE, update projection and total, verify unique daily reward, write reward/outbox, commit. No local dictionary/lock as final guarantee. Consumer retries safe; separate scope/DbContext per message. For deletion, subtract only previously active projection; duplicate deletion cannot subtract again. Use same lock order in all processing; retry transient DB conflicts with bounded backoff.

Outbox publisher: transactionally select small pending batch using FOR UPDATE SKIP LOCKED (queue-like table), publish stable event IDs with persistent messages, mandatory routing/returned-message detection and publisher confirmations, mark published only after confirmed routed acceptance, release lock/commit, retry failures with backoff. Crash between publish/commit can duplicate sends, so consumer idempotency is required. Do not hold DB locks indefinitely; timeout broker calls; use small batches. Include dead-letter path for unrecoverable messages, bounded retries for transient failures; no infinite hot requeue. Consumer ACK only after DB commit; duplicate delivery still ACK after dedup. Never promise exactly-once transport. Add readiness checks and structured logs; no sensitive payload logging.

## 9. Test and acceptance gates

- Unit tests from day 1: domain invariants, validators, handlers using reasonable fakes, threshold 19.99/20.00/20.01, already-awarded, new day/user, deletes, status transitions, sharing authorization, pagination validation.
- Integration against actual PostgreSQL and RabbitMQ: register/login/logout/revocation/suspended; owner/recipient/non-owner; duplicate email/share; public link 200 -> revoke -> 410; filter/sort/header, monthly SUM; two consumers 18+3+3 => 24 and one badge; redelivery and delete-before-create; broker interruption and worker restart. Test same event twice. Check that an outbox row is persisted with business data.
- Verify backend line coverage actually >70%; aim for 80%. Do not exclude application code just to reach threshold. Exclude generated EF migration code with documented filters if needed. Report measured coverage and failed or skipped tests honestly. Produce coverage report and badge from actual results.
- Health endpoints for each host; liveness no dependency check, readiness DB/broker/necessary dependencies, report documented dependency behavior during transient failures.
- CI: restore, build with Roslyn/StyleCop, tests and threshold, build Docker images tagged commit SHA, start entire compose stack and run integration/smoke tests, push images to GHCR after successful checks on trusted branch. No pushes from untrusted PRs, no registry creds committed.
- Document one-time local .env setup with generated safe development credentials, then `docker compose up --build` as single launch command. Migrations automatic on startup; for local compose run one initial migrator/service instance per DB, don't race scaled replicas on migration. Supply .env.example containing placeholders only and instructions to generate secrets; no actual secrets tracked. Swagger reachable via gateway, expose explicit service-specific Swagger docs/UI routes so gateway is single client entry point. Document sample users and safe demo steps without real credentials.
- README final: setup, endpoints, assumptions, architecture diagram PNG/SVG, data ownership, event flow, why microservices/RabbitMQ, trade-offs/failure modes, how to run tests/coverage, how to demo, known limitations and CI. Deliver Postman or .http collection and repository URL.

## 10. Implement in these milestones, one Git branch at a time

| Date | Branch | Scope / done condition |
|---|---|---|
| 17 Dec AM | feature/01-solution-foundation | Git + projects/references, packages, Docker baseline PostgreSQL/RabbitMQ, migrations stubs, four processes start, gateway routes/health, CI basic restore/build; no unfinished fake business endpoints |
| 17 Dec PM | feature/02-identity-auth | Identity DB/migrations, register/login/logout, sessions, admin status/audit outbox, JWT, rate limit, auth tests |
| 18 Dec AM | feature/03-journey-crud | Journey model/migrations, create/get/delete, ownership, validation, outbox rows, admin filtering/sorting, monthly stats, tests |
| 18 Dec PM | feature/04-sharing-public-links | direct share/unshare/feed, public token lifecycle and audit, concurrency checks, tests |
| 19 Dec AM | feature/05-rewards-messaging | RabbitMQ topology, publisher, idempotent consumer, daily totals/badge, deletion behavior, reward event update, concurrency/retry tests |
| 19 Dec PM | feature/06-reliability-observability | correlation ID, JSON logs, readiness, exception mapping, broker/restart failure tests |
| 20 Dec AM | feature/07-tests-ci | complete tests; actual >70% coverage, StyleCop, smoke/compose CI, GHCR push SHA-tagged images on trusted main |
| 20 Dec PM | docs/08-submission | README, architecture.svg, HTTP collection, clean clone + compose verification and demo script, repository delivery |

Review and merge only when a milestone builds/tests. Use 20 Dec as deadline, 21 Dec for demo & interview practice only; ideally reserve several hours on 20 Dec for clean startup and fixes. At end 18 Dec, if core functionality isn't working, explicitly reevaluate microservices scope against allowed modular monolith fallback; do not silently cut mandatory business functionality or security.

## 11. Git workflow (PowerShell terminal, on your own laptop)

Create a new private repository on GitHub, unless you deliberately choose public per assessment. Invite reviewer as required at submission. Clone/create locally; keep the assessment attachment private and do not commit it without permission. Initial example for a local empty folder and previously created empty remote:

```powershell
git init -b main
git add .gitignore README.md NavigationPlatform-Codex-Plan.md
git commit -m "docs: establish project architecture and implementation plan"
git remote add origin <YOUR_REPOSITORY_URL>
git push -u origin main
git switch -c feature/01-solution-foundation
```

Alternatively clone existing repository; do not reinitialize it or overwrite existing files. In each branch:

```powershell
git status
git diff
dotnet restore
dotnet build --no-restore
dotnet test --no-build
git add <reviewed-files>
git diff --cached
git commit -m "feat: scaffold navigation services and local infrastructure"
git push -u origin HEAD
```

Open PR into main; review diff and CI, merge. Then before next milestone:

```powershell
git switch main
git pull --ff-only
git switch -c feature/02-identity-auth
```

Commit smaller coherent units if useful (test: cover reward threshold, fix: prevent duplicate share, docs: describe event flow). Do not stage .env, secrets, bin/obj, .vs, TestResults (commit only intended report/badge), real credentials or machine-specific files. Use no force-push, no destructive reset, no fake test results.

## 12. First Codex prompt — copy tomorrow

Read NavigationPlatform-Codex-Plan.md in the repository root. Treat its listed design and business rules as the current proposed specification and the assessment as the source of requirements. Work **only** on milestone 01, on feature/01-solution-foundation. Inspect repository and installed SDK/Docker first (do not assume they exist). Present the exact solution structure, project references and package choices before modifying files. Scaffold the four independently executable hosts and clean layers, .NET 10, central package management, PostgreSQL with isolated logical DBs, RabbitMQ, gateway, health endpoints, and compose baseline. Enable build/analyzers and basic tests without implementing identity or journey business features yet. Verify dotnet restore/build/test and docker compose config/up/health where available. Explain in Albanian what every created file is responsible for, why the reference direction is correct and the exact startup order. Show the actual command results and git diff summary. Stop, do not commit or push, and ask for review before milestone 02.

## 13. Repeat this prompt for later milestones

Read the blueprint and current code, inspect git status. Implement only milestone [number / name] on the corresponding feature branch. Before coding, briefly explain the request/event flow, affected files, key trade-off, tests and expected behavior. After coding, run relevant tests, show results, explain code and dependencies in Albanian, list each acceptance criterion PASS/FAIL/not tested, demonstrate concrete API/event scenarios, and ask me 3 technical questions in Albanian. Do not move to the next milestone, commit, push or change unrelated architecture without my review.

## Reference documentation

- .NET support policy: https://dotnet.microsoft.com/en-us/platform/support/policy
- Npgsql EF Core 10: https://www.npgsql.org/efcore/release-notes/10.0.html
- JWT validation: https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication
- Scoped services inside BackgroundService: https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service
- EF transactions: https://learn.microsoft.com/en-us/ef/core/saving/transactions
- RabbitMQ confirms/acks: https://www.rabbitmq.com/docs/confirms
- PostgreSQL locking: https://www.postgresql.org/docs/current/sql-select.htm
- YARP: https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/yarp/getting-started

Exact minor/patch NuGet image versions and license obligations must be verified at restore/setup; this is a design spec not a guaranteed compatibility matrix.
