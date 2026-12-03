# 1. Modular monolith instead of microservices

**Status:** accepted

## Context
The system has two runtime parts: an API and an integration worker. Both work on the same
data (products, stock, orders).

## Decision
One solution with a clean-architecture layering (Domain → Application → Infrastructure → Api/Worker)
and a single database. The API and the worker are separate processes but share the Application
and Domain code.

## Why
- Stock reservation has to be consistent. With one database that's a normal transaction plus a
  concurrency token. With separate services it would need sagas / eventual consistency, which is
  a lot of complexity for no real gain at this size.
- Separate processes still let the worker be scaled, deployed and restarted on its own.
- If one part ever needs to be split out, the layer boundaries make that easier.

## Consequences
- The worker writes to the database directly instead of going through the API's HTTP endpoints.
  That's fine because it uses the same `OrderService`, so the same rules apply.
