# LagerFlow

Order and inventory API with an ERP integration worker, built with .NET 10.

I built this to practice the kind of backend work I do day to day (APIs, OData,
system integration, keeping data consistent in production) in a C#/.NET stack
end to end: from domain model to Docker and CI.

[![CI](../../actions/workflows/ci.yml/badge.svg)](../../actions/workflows/ci.yml)

**Tech stack:** C# · .NET 10 · ASP.NET Core Web API · EF Core · SQL Server · OData · JWT ·
FluentValidation · Serilog · Polly (Http.Resilience) · xUnit · Testcontainers · Angular 22 · TypeScript ·
Docker · nginx · GitHub Actions

![Admin overview](docs/images/dashboard-overview.png)

## What it does

- **Products / stock** – admins manage the catalogue, everyone can query it through OData
  (`/odata/Products?$filter=StockQuantity lt 10&$orderby=Name`).
- **Orders** – users place orders, stock is reserved immediately and released again on cancel.
  An order goes `Pending → Confirmed → Shipped` (or `Cancelled`).
- **Dashboard** – Angular 22 frontend (in Danish): sign up / log in, browse stock and handle orders.
  New accounts always get the `User` role, admin actions are only shown to admins (and enforced by the API).

  | Orders | Stock history |
  |---|---|
  | ![Orders](docs/images/dashboard-orders.png) | ![Stock history](docs/images/dashboard-stock-history.png) |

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
    Api --> Db[(SQL Server)]
    Worker[LagerFlow.Worker] -->|poll + ack, API key| Erp[ERP - FakeErp]
    Worker --> Db
```

```
src/
  LagerFlow.Domain          entities + business rules, no dependencies
  LagerFlow.Application     use cases (services), DTOs, validation
  LagerFlow.Infrastructure  EF Core, SQL Server, JWT, password hashing
  LagerFlow.Api             ASP.NET Core controllers, auth, OData, middleware
  LagerFlow.Worker          ERP import background service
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
dotnet test
```

The integration tests start SQL Server in a container, so Docker needs to be running.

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
- Outbox pattern if the API had to publish events to other systems
- Frontend tests (component tests + a Playwright smoke test)
- Deploy to Azure (App Service + Azure SQL + Key Vault for secrets)
