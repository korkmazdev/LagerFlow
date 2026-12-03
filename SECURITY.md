# Security notes

What the API does to protect itself and its data, mapped roughly to the OWASP Top 10.
This is a portfolio project, but I tried to make the defaults the ones I'd want in production.

## Authentication
- JWT bearer tokens (HS256), 30 min lifetime, 30 s clock skew.
  Issuer, audience, signature, lifetime and algorithm are all validated (`alg: none` is rejected).
- Passwords are hashed with ASP.NET Core Identity's `PasswordHasher` (PBKDF2, random salt).
  Old hashes are upgraded automatically on login.
- Password policy: minimum 12 characters (length over complexity rules, per NIST 800-63B).
- Login returns the same message for "unknown user" and "wrong password", and does a dummy
  hash for unknown users so the response time doesn't give it away either.
- Account lockout: 5 failed attempts → locked for 15 minutes.
- Rate limit: 10 requests/minute per IP on `/api/auth/*`, plus a global per-user limit.
- Self-registration always creates a `User`. There is no way to make yourself admin through the API.

## Authorization (Broken Access Control)
- A fallback policy requires an authenticated user on **every** endpoint. Public endpoints have to
  opt out explicitly with `[AllowAnonymous]` (only auth and `/health`).
- Admin-only actions use a policy (`AdminOnly`).
- Users can only see and cancel their own orders. The customer email always comes from the token,
  never from the request body. Other users' orders return `404` rather than `403`,
  so you can't probe which order ids exist.

## Input handling
- All request DTOs are validated with FluentValidation (lengths, ranges, formats).
- EF Core parameterises all queries. No raw SQL.
- OData is read-only and limited: `$top` max 100, page size 50, no `$expand`.
- Request body size is capped at 1 MB. List endpoints clamp page size to 100.

## Data integrity
- Optimistic concurrency (`rowversion`) on products prevents lost updates and overselling.
- DB check constraint on stock, and unique indexes on SKU, user email and ERP order id.

## Error handling and logging
- A global exception handler returns RFC 7807 `ProblemDetails` with a trace id.
  Unknown errors become a generic 500: no stack traces, SQL or exception messages leak out.
- Structured logging with Serilog. Passwords and tokens are never logged.

## Transport and headers
- HTTPS redirection + HSTS outside Development.
- `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy` and a strict CSP on API responses.
- The `Server` header is removed.
- CORS only allows the explicitly configured origins.

## Frontend
- Served by nginx with a strict CSP (no inline scripts, `connect-src 'self'`), `X-Frame-Options: DENY`
  and no server version. nginx proxies `/api` to the backend, so the browser talks to one origin only.
- The token is kept in `sessionStorage` and only attached to requests for our own API.
  It is readable by JavaScript, so XSS prevention (Angular's escaping + CSP) is what protects it.
  Moving to an httpOnly cookie is listed under known gaps.
- Route guards are only for UX. Every permission check happens in the API.

## Secrets and supply chain
- No real secrets in the repo. `docker-compose` reads them from `.env` (git-ignored); the app
  refuses to start if the JWT key is missing or shorter than 256 bits.
  The values in `appsettings.Development.json` are local dev only.
- The ERP integration uses an API key compared in constant time.
- Containers run as a non-root user. The database port is bound to `127.0.0.1` only.
- CI fails on known vulnerable NuGet and npm packages (`dotnet list package --vulnerable`,
  `npm audit`), and Dependabot
  keeps dependencies up to date.

## Known gaps
- No refresh tokens / token revocation yet.
- Token in `sessionStorage` instead of an httpOnly cookie.
- Swagger is only enabled in Development.
- Seeding and migrations on startup are dev-only; in production they'd run as a pipeline step.
