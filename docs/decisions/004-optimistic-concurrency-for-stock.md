# 4. Optimistic concurrency for stock

**Status:** accepted

## Context
Several requests (API users and the ERP worker) can reserve the same product at the same time.

## Decision
`Product.RowVersion` is a SQL Server `rowversion` used as an EF Core concurrency token.
A `DbUpdateConcurrencyException` is turned into `409 Conflict` and the client retries.
A check constraint `StockQuantity >= 0` is a second line of defence.

## Alternatives considered
- **Pessimistic locking** (`UPDLOCK` / serializable transaction): correct, but holds locks and
  needs raw SQL. Conflicts are rare here, so it's not worth it.
- **Atomic `UPDATE ... SET Stock = Stock - @n WHERE Stock >= @n`**: very efficient, but the stock
  rule would then live in SQL instead of in the domain model.

## Consequences
Under heavy contention on one product some requests get a 409 and have to retry.
That's verified by the `Concurrent_orders_never_oversell` integration test.
