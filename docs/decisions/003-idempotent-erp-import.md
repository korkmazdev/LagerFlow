# 3. Idempotent ERP import (at-least-once + idempotency key)

**Status:** accepted

## Context
The ERP exposes "pending orders" and an "ack" endpoint. Orders stay pending until acked.
The network can fail at any point, and the worker can crash between saving an order and acking it.

## Decision
- Process: fetch → save order → ack.
- The ERP order number is stored as `Order.ExternalId` with a unique (filtered) index.
- `OrderService.CreateAsync` returns the existing order if the `ExternalId` is already there.
- HTTP calls use the standard resilience handler (retry with exponential backoff + jitter,
  timeout, circuit breaker).

## Why
Exactly-once delivery over HTTP isn't really possible. At-least-once delivery combined with an
idempotent receiver gives the same result and is simple to reason about.

## Consequences
- Orders rejected for business reasons (out of stock, unknown SKU) are acked and logged so they
  don't block the queue forever. A dead-letter table for manual follow-up would be the next step.
- Concurrency conflicts are *not* acked, so they're retried on the next poll.
