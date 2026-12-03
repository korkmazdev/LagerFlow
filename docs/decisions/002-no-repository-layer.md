# 2. Use DbContext directly instead of a repository per entity

**Status:** accepted

## Context
A common pattern is `IProductRepository`, `IOrderRepository`, etc. on top of EF Core.

## Decision
The Application layer depends on an `IAppDbContext` interface that exposes the `DbSet`s, and
nothing else.

## Why
- `DbContext` already is a unit of work and `DbSet` already is a repository. An extra layer was
  mostly pass-through methods.
- Services can still use LINQ, `Include`, projections and `IQueryable` (which OData needs).
- Integration tests run against a real SQL Server, so I don't need repositories to mock the database.

## Consequences
- Application references `Microsoft.EntityFrameworkCore` (for `DbSet` and async LINQ). I accepted
  that coupling. Domain still has no EF dependency.
