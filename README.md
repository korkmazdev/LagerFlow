# LagerFlow

Order and inventory API with an ERP integration worker, built with .NET 10.

I built this to practice the kind of backend work I do day to day (APIs, OData,
system integration, keeping data consistent in production) in a C#/.NET stack
end to end: from domain model to Docker and CI.

[![CI](../../actions/workflows/ci.yml/badge.svg)](../../actions/workflows/ci.yml)

**Tech stack:** C# · .NET 10 · ASP.NET Core Web API · EF Core · SQL Server · OData · JWT ·
RabbitMQ · Redis (HybridCache) · OpenTelemetry · FluentValidation · Serilog · Polly (Http.Resilience) ·
xUnit · Testcontainers · Angular 22 · TypeScript · Vitest · Docker · nginx · GitHub Actions

![Admin overview](docs/images/dashboard-overview.png)

Runs on Azure Container Apps + Azure SQL, deployed from GitHub Actions with OIDC — see [docs/DEPLOY.md](docs/DEPLOY.md).

## What it does

- **Products / stock** – categories, warehouse shelf locations (`A-01-2` = aisle-rack-shelf) and a
  reorder point per product. Staff query the catalogue through OData
  (`/odata/Products?$filter=StockQuantity lt ReorderPoint&$orderby=Location`) and can export it as CSV.
- **Shop** – customers browse by category and order. They get their own endpoint (`/api/shop/products`)
  that leaves out internal data: no shelf locations, reorder points or exact stock, only "in stock" /
  "3 left". The cart is kept in the browser per user, prices always come from the API.
- **Orders** – stock is reserved when the order is placed and released again on cancel.
  An order goes `Pending → Confirmed → Shipped` (or `Cancelled`). Staff can search, confirm many orders
  at once (each in its own transaction, so one bad order doesn't block the rest) and print a
  **pick list**: everything to pick for the confirmed orders, summed per product and sorted by shelf,
  so the picker walks the warehouse once.
- **Dashboard** – Angular 22 frontend (in Danish). New accounts always get the `User` role; what
  staff see is decided by permissions, and enforced by the API, not only hidden in the UI.

  | Products | Shop |
  |---|---|
  | ![Products](docs/images/dashboard-products.png) | ![Shop](docs/images/shop.png) |
  | **Orders** | **Pick list** |
  | ![Orders](docs/images/dashboard-orders.png) | ![Pick list](docs/images/pick-list.png) |
  | **Order detail** | **Stock history** |
  | ![Order detail](docs/images/order-detail.png) | ![Stock history](docs/images/dashboard-stock-history.png) |

- **Stock ledger** – every stock change is stored as a movement (who, why, which order, stock after),
  so you can always answer "why do we have 3 left?". Admins see it per product.
- **Overview** – admin dashboard with revenue, orders per day, low stock and order status, served by
  one aggregated endpoint (SQL `GROUP BY`s, not one request per number).
- **ERP integration** – a background worker polls an external ERP for new orders and imports them.
  The ERP is unreliable on purpose (see `tools/LagerFlow.FakeErp`) to show retries and idempotency.

## Architecture

```mermaid
flowchart LR
    Browser[Angular dashboard] --> Nginx[nginx]
    Nginx -->|/api, /odata| Api[LagerFlow.Api]
    Client[Swagger / other clients] -->|JWT| Api
    Api -->|data + outbox, one transaction| Db[(SQL Server)]
    Api <--> Cache[(Redis)]
    Worker[LagerFlow.Worker] -->|poll + ack, API key| Erp[ERP - FakeErp]
    Worker --> Db
    Worker -->|publish outbox| Mq[[RabbitMQ]]
    Mq -->|consume| Worker
    Worker <--> Cache
    Api -. OTLP .-> Otel[Aspire dashboard]
    Worker -. OTLP .-> Otel
```

```
src/
  LagerFlow.Domain          entities + business rules, no dependencies
  LagerFlow.Application     use cases (services), DTOs, validation
  LagerFlow.Infrastructure  EF Core, SQL Server, JWT, outbox + RabbitMQ, cache, OpenTelemetry
  LagerFlow.Api             ASP.NET Core controllers, auth, OData, middleware
  LagerFlow.Worker          ERP import, outbox publisher, event consumers
web/                        Angular dashboard (served by nginx in Docker)
tools/
  LagerFlow.FakeErp         fake external system for local dev
tests/
  LagerFlow.UnitTests       domain rules
  LagerFlow.IntegrationTests  full API against a real SQL Server (Testcontainers)
```

It's a modular monolith with a clean-architecture layout: dependencies point inwards and
the domain doesn't know about EF or HTTP. The reasoning behind the bigger decisions is in
[`docs/decisions`](docs/decisions).

## Things I spent time on

**Not overselling stock.** `Product` has a SQL Server `rowversion` used as a concurrency
token. If two requests try to take the last item at the same time, one of them gets a
`409 Conflict` instead of both succeeding. There's an integration test that fires
10 parallel orders at a product with 3 in stock (`Concurrent_orders_never_oversell`).
A check constraint (`StockQuantity >= 0`) backs this up in the database itself.

**Importing ERP orders exactly once.** The ERP delivers *at least once*: it keeps sending an order
until we acknowledge it. The ERP order number is stored as `ExternalId` with a unique index, and
importing an order that already exists just returns the existing one. So a crash between
"save" and "ack" can't create duplicates.

Orders that break a business rule (out of stock, unknown SKU) go to a **dead-letter table** instead of
blocking the queue. Admins see them on the Integration page and can retry after restocking, or dismiss them. HTTP calls go through
`Microsoft.Extensions.Http.Resilience` (retry with backoff, timeout, circuit breaker).

**Events without losing or inventing any (transactional outbox).** Order and stock changes raise
domain events (`order.placed`, `order.shipped`, `stock.low`, ...). They are written to an `OutboxMessages`
table *in the same transaction* as the change, and the worker publishes them to a RabbitMQ topic
exchange with publisher confirms. Publishing straight from the request can't be made atomic with the
SQL commit: you'd either lose events when the broker is down or announce changes that were rolled back.
The publisher claims rows with `UPDLOCK, READPAST`, so several workers can run side by side.
Delivery is at-least-once, so consumers dedupe on the message id (`ProcessedMessages`, saved in the
same transaction as the handler's work), retry a few times and then dead-letter. The first consumer turns
events into (simulated) customer emails and low-stock alerts, shown as an activity feed for staff.
There's an integration test that runs the whole pipeline against a real RabbitMQ in Testcontainers.

**One trace from click to consumer (OpenTelemetry).** The API and worker export traces, metrics and
logs over OTLP (the Aspire dashboard in docker-compose shows them). The trace context is stored with the
outbox row and sent as a `traceparent` header, so a single trace shows the HTTP request, the SQL
transaction, the RabbitMQ publish and the consumer's SQL in the worker:

![Distributed trace](docs/images/distributed-trace.png)

Business metrics too: orders and revenue by source, stock concurrency conflicts, outbox lag.

**Caching that stays correct.** The overview's aggregate queries are cached with `HybridCache`
(in-memory L1 + Redis L2, with stampede protection), ~800 ms cold vs. single-digit ms warm. Invalidation
isn't left to each endpoint: `AppDbContext` clears the cache tag after any save that touches orders,
products or failed imports. A test checks the dashboard is up to date right after an order.

**Security.** See [SECURITY.md](SECURITY.md) for the full list. In short: JWT auth with every
endpoint locked down by default, roles, per-user data access, rate limiting and lockout on login,
PBKDF2 password hashing, input validation, security headers, no secrets in the repo, and
errors that don't leak internals.

## Running it

Requirements: Docker. (.NET 10 SDK if you want to run outside Docker or run the tests.)

```bash
cp .env.example .env        # then change the values
docker compose up --build
```

- Dashboard: http://localhost:4200
- Traces, metrics, logs (Aspire dashboard): http://localhost:18888
- RabbitMQ management: http://localhost:15672 (user `lagerflow`, `RABBITMQ_PASSWORD` from `.env`)
- Swagger: http://localhost:8080/swagger
- Health: http://localhost:8080/health
- Log in as the seeded admin: `admin@lagerflow.local` / the `ADMIN_PASSWORD` from `.env`,
  then click *Authorize* in Swagger and paste the token.

After ~20 seconds the worker starts importing orders from the fake ERP. `docker compose logs -f worker`
shows the retries when the ERP returns 503.

### Frontend dev server

```bash
cd web
npm install
npx ng serve      # http://localhost:4200, proxies /api and /odata to localhost:8080
```

### Tests

```bash
dotnet test                        # unit + integration
cd web && npx ng test --watch=false  # frontend (Vitest)
```

The integration tests start SQL Server and RabbitMQ in containers, so Docker needs to be running.
The frontend tests cover the risky client-side auth logic: refresh-and-retry on 401, one shared
refresh for parallel requests (a second one would trip the API's token reuse detection), and the 2FA login step.

## Authentication & roles

- 15 min access token in memory + rotating refresh token in an httpOnly, `SameSite=Strict` cookie.
  A replayed (already used) refresh token revokes the whole session family.
- Three roles mapped to permissions: **Admin** (everything), **Warehouse** (restock, process orders,
  dashboard) and **User** (shop + own orders).
- Admin pages: *Brugere* (change role, disable/enable, see sessions) and *Sikkerhedslog*
  (logins, lockouts, token reuse, role changes with IP). *Min konto*: change password, log out everywhere.
- **Two-factor (TOTP)** with any authenticator app. The secret is AES-256-GCM encrypted with a key
  that is not in the database, codes can't be replayed, wrong codes count towards the lockout, and
  10 hashed one-time recovery codes cover a lost phone (admins can also reset 2FA).

  | User management | Security log | 2FA setup |
  |---|---|---|
  | ![Users](docs/images/dashboard-users.png) | ![Security log](docs/images/dashboard-security-log.png) | ![2FA](docs/images/account-2fa.png) |

See [SECURITY.md](SECURITY.md) for details.

## API overview

| Method | Route | Who |
|---|---|---|
| POST | `/api/auth/register` | anyone |
| POST | `/api/auth/login` | anyone |
| POST | `/api/auth/refresh`, `/logout` | refresh cookie + `X-LagerFlow-Client` header |
| POST | `/api/auth/logout-all`, `/change-password` · GET `/api/auth/me` | logged in |
| GET / PUT / POST | `/api/users`, `/api/users/{id}/role`, `/disable`, `/enable` | admin |
| GET | `/api/security-events` | admin |
| POST | `/api/auth/mfa/verify` | password step done (challenge token) |
| POST | `/api/auth/mfa/setup`, `/enable`, `/disable`, `/recovery-codes` | logged in |
| POST | `/api/users/{id}/reset-mfa` | admin |
| GET | `/odata/Products` | logged in |
| GET | `/api/products/{id}` | logged in |
| POST / PUT | `/api/products`, `/api/products/{id}` | admin |
| POST | `/api/products/{id}/restock` | admin, warehouse |
| GET | `/api/orders` | own orders (staff: all) |
| POST | `/api/orders` | logged in |
| POST | `/api/orders/{id}/cancel` | owner or staff |
| POST | `/api/orders/{id}/confirm`, `/ship` | admin, warehouse |
| GET | `/api/orders/stats` | own counts (staff: all) |
| GET | `/api/products/{id}/movements` | admin, warehouse |
| GET | `/api/dashboard` | admin, warehouse |
| GET | `/api/integration/failed-imports` | admin |
| POST | `/api/integration/failed-imports/{id}/retry`, `/dismiss` | admin |

## What I'd do next

- Require 2FA for staff roles (policy instead of opt-in)
- Playwright end-to-end smoke test in CI
- Real email delivery behind the notification consumer (and a second consumer, e.g. ERP status sync)
- Deploy to Azure (App Service + Azure SQL + Key Vault for secrets)
