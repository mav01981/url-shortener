# Snip – URL Shortener

A full-stack URL shortener: **ASP.NET Core 8** + **EF Core / SQLite** on the back end, **React 18 + TypeScript (Vite)** on the front end, served together through **Nginx** and orchestrated with **Docker Compose**.

---

## Project structure

```
backend/
  UrlShortener.Api/       ASP.NET Core Web API (controllers, service, EF Core SQLite)
  UrlShortener.Tests/     xUnit unit + integration tests
  Dockerfile              build → test → publish, runs as a non-root user
frontend/
  src/                    React app (components, hook, API client, types)
  nginx.conf              serves the SPA and proxies API routes to the API
  Dockerfile              Vite build → Nginx runtime
docker-compose.yml        api + web, with a named volume for the database
```

**Request flow (Docker):** browser → `web` (Nginx on :80) → static SPA, with `/shorten`, `/urls` and `/{alias}` proxied to `api:8080` over the compose network. The browser therefore only ever talks to one origin, so CORS is not involved.

---

## Running it

### Docker (recommended)

Requires Docker with Compose v2.

```bash
docker compose up --build      # http://localhost:3000
docker compose down            # stop; keeps the database volume
docker compose down -v         # stop and delete the database
```

Only the frontend is published (`:3000`). The API is reachable from the host solely through the Nginx proxy, which is also how the app calls it.

The page size can be changed without rebuilding:

```bash
PAGING_PAGE_SIZE=2 docker compose up -d
```

`appsettings.json` is baked into the image at build time, so on-disk edits to `Paging:PageSize` only take effect after a rebuild — the environment variable is the runtime lever (compose maps it to `Paging__PageSize`).

### Local development

Requires .NET 8 SDK and Node 20+.

```bash
# API — http://localhost:8080 (Swagger UI at /swagger in Development)
dotnet run --project backend/UrlShortener.Api

# Frontend — http://localhost:3000, proxying API routes to :8080
cd frontend
npm install
npm run dev
```

The database file is created next to the API project on first start (`urlshortener.db`, see `DatabasePath`).

### Tests

```bash
cd backend && dotnet test      # unit + integration (SQLite, full HTTP stack)
cd frontend && npm test        # component, hook and API-client tests
cd frontend && npm run lint    # ESLint over the frontend source
cd frontend && npm run build   # type-check (tsc) + production bundle
```

---

## API

| Method | Path | Description |
|---|---|---|
| `POST` | `/shorten` | Create a shortened URL |
| `GET` | `/urls?page=N` | List shortened URLs, newest first, one page at a time |
| `GET` | `/{alias}` | Redirect to the full URL |
| `DELETE` | `/{alias}` | Delete a shortened URL |

`shortUrl` is built from the host the request arrived on (`{scheme}://{host}/{alias}`), so it is `http://localhost:3000/...` through the Docker proxy and `http://localhost:8080/...` when calling the API directly in development.

### `POST /shorten`

```json
{
  "fullUrl": "https://example.com/very/long/path",
  "customAlias": "my-alias"
}
```

`customAlias` is optional; when omitted a 7-character alias is generated.

**201 Created**

```json
{
  "alias": "my-alias",
  "fullUrl": "https://example.com/very/long/path",
  "shortUrl": "http://localhost:3000/my-alias"
}
```

**400 Bad Request** when `fullUrl` is missing, not a valid `http`/`https` URL, or longer than 2048 characters (before or after encoding), the alias is malformed or reserved, or the alias is already taken. A URL that is too long returns `{ "error": "fullUrl must not exceed 2048 characters." }`.

### `GET /urls`

Returns one page, newest first. The page size is server-side configuration (`Paging:PageSize`, default 20); the caller chooses only the page.

**200 OK**

```json
{
  "items": [
    {
      "alias": "my-alias",
      "fullUrl": "https://example.com/very/long/path",
      "shortUrl": "http://localhost:3000/my-alias"
    }
  ],
  "page": 1,
  "pageSize": 5,
  "totalCount": 1,
  "totalPages": 1
}
```

A missing page, or one below 1, falls back to page 1. A page past the end returns an empty `items` array with the real `totalCount`/`totalPages`.

### `GET /{alias}`

`302 Found` with a `Location` header pointing at the full URL, or `404 Not Found`.

### `DELETE /{alias}`

`204 No Content` when a row was deleted, `404 Not Found` when the alias does not exist.

### Errors

Unexpected failures return `500`; rejected input returns `400`. Both use the same envelope (an untrusted `Host` header is rejected earlier with a plain `400`):

```json
{ "error": "The alias 'my-alias' is already taken." }
```

---

## Configuration

| Setting | Default | Purpose |
|---|---|---|
| `DatabasePath` | `urlshortener.db` | SQLite file location (`/data/urlshortener.db` in the image) |
| `Paging:PageSize` | `20` if unset; `5` in `appsettings.json` and compose | Entries per page; validated as positive at startup |
| `AllowedOrigins` | localhost:3000 / :5173 | CORS origins, for running the API and dev server separately |
| `AllowedHosts` | `localhost;127.0.0.1` | Host names accepted in the `Host` header; must not be `*` |

Any setting can be overridden by environment variables using ASP.NET Core's `__` convention, e.g. `Paging__PageSize=10`.

`AllowedHosts` and `AllowedOrigins` are read and checked at startup by extension methods in `Extensions/ConfigurationExtensions.cs`. A missing list or a `*` stops the app from starting.

---

## Design notes

**Persistence** — SQLite via EF Core: a single file, no database server to run, volume-mounted in Docker so data survives `docker compose down`. The schema is created on startup with `EnsureCreated`.

**Aliases** — 2–64 characters, ASCII letters/digits/hyphens only. Custom aliases are trimmed and folded to lowercase, then validated in one place, an `Alias` value object that also owns random generation (7 characters, lowercase + digits), so writing, reading and deleting all agree on what an alias is. The names `urls`, `shorten` and `swagger` are reserved and rejected with `400`. Generated aliases rely on the database's unique index: a rare collision returns `400` as an alias already taken.

**Full URLs** — `fullUrl` is parsed once when the link is created and stored in its canonical ASCII form: path and query are percent-encoded, the host is converted to punycode, and an empty path becomes `/` (so `https://example.com` is stored as `https://example.com/`). The response and the list return the stored value. This keeps the `Location` header valid, because HTTP headers cannot carry raw non-ASCII characters. The URL must be at most 2048 characters, matching the `ShortenedUrl.FullUrl` column. SQLite does not enforce column lengths, so the limit is checked in two places: the request DTO (`[MaxLength]` and `HttpUrl.IsValid`) and `HttpUrl.Normalize`. The check uses the stored form too, because percent-encoding can make it longer than the input (for example, each `é` becomes `%C3%A9`).

**Paging and ordering** — `GET /urls` pages in the database with `Skip`/`Take`, ordered by `CreatedAt` descending with `Id` as a tiebreaker so entries cannot shuffle between pages when timestamps collide.

**Delete** — a single `ExecuteDelete` statement rather than read-then-remove, so two concurrent deletes cannot both load the row and then fight over it; the loser deletes zero rows and gets a 404 instead of a 500.

**Cancellation** — every API and service method takes a `CancellationToken`, bound to `RequestAborted` by MVC, so work stops when the client disconnects. `DeleteAsync` passes the token to `ExecuteDeleteAsync`. It has no separate pre-check, and there is no test for a cancelled delete.

**Error handling** — every error body comes from one `ErrorResponse` record, `{ "error": "..." }`. Model validation in `Program.cs` and the `NotFound` results in the controller return it directly. Expected failures (invalid alias, alias taken) are typed domain exceptions; `GlobalExceptionMiddleware` maps them to `400` with the same record and logs them at information level. Anything else becomes a logged `500`.

**Front end** — a single `useUrlShortener` hook owns state and API interaction; components (`UrlTable`, `Pagination`, `ShortenForm`, `ResultBanner`) are presentational. Deleting refetches the current page rather than splicing locally, and stepping back a page when the last one empties.

**Testing** — the API is covered by service-level tests and integration tests through `WebApplicationFactory` against in-memory SQLite (real provider, real HTTP pipeline). Each integration test gets a fresh factory and database; the factory owns the SQLite connection and disposes it with the test. The front end has component, hook and API-client tests.