# Pho

Pho is a **mock web service** — a configurable stub server that imitates real web services during testing (comparable to WireMock, Mockoon, or MockServer). Define fake endpoints and canned responses in a web UI; Pho serves them so a system under test can run against a controllable stand-in, and it records received requests so calls can be verified.

**Why use it?** Real dependencies are slow, flaky, rate-limited, and rarely fail on demand. With Pho you control exactly what the "other service" answers, switch between behaviors without touching test code, and see exactly what your system called.

**Key features**

- Stubs matched on method, path (exact, wildcard, regex), query parameters, headers and body, with optional case-insensitive matching
- Nested groups, enable/disable (singly or in bulk), duplicate, drag-and-drop organization
- Whole-configuration undo/redo, including undoing a group deletion
- Received-request log with filtering, paging and full request detail
- JSON/XML body formatting and validation, Basic-auth header helper, spell-check hints, light/dark theme
- Export/import for backup; runs as a single Docker container; works behind a reverse proxy
- An MCP endpoint so AI agents (Claude Code and other MCP clients) can do everything the admin UI does

**How to use it**

1. Open the admin UI (port 8931) and define a stub: what request to match and what response to return.
2. Point the system under test at the mock-serving surface (port 8932) instead of the real service.
3. Open the received-requests view to check what was called.

Or let an AI agent do steps 1 and 3: point any MCP client at `http://<host>:8931/mcp` (Streamable HTTP, no credentials). For Claude Code:

```bash
claude mcp add --transport http pho http://localhost:8931/mcp
```

Deployment instructions follow; the full behavior is in [SPEC.md](SPEC.md). Contributors and AI agents: start with [AGENTS.md](AGENTS.md). Planned work is tracked in [TODO.md](TODO.md).

## Tech stack

.NET 10 · ASP.NET Core · Blazor (Interactive Server) · EF Core + SQLite · MCP C# SDK · xUnit + FluentAssertions.

## Deploying with Docker Compose

Pho deploys as a **single container** (SQLite is in-process — no separate database service).

### Prerequisites

- Docker Engine, plus either flavor of Docker Compose:
  - **Compose v2** — `docker compose` (verify with `docker compose version`), or
  - **Compose v1** — `docker-compose` **1.24.1 or newer** (verify with `docker-compose version`).

The compose file uses format `3.7`, which both support, so no server upgrade is required. The commands below use `docker compose` (v2); on older servers just substitute `docker-compose` (with a hyphen). The `install.sh` script auto-detects whichever you have.

### Quick install (one command)

On any Linux machine with Docker, run:

```bash
bash <(curl -fsSL https://raw.githubusercontent.com/tadams1138/Pho/main/install.sh)
```

The installer asks which **admin** and **mock** ports to use — press **[Enter]** to accept the defaults (8931 / 8932) — then downloads the source, builds the image, and starts Pho with Docker Compose. **git is not required**: if it isn't installed, the script fetches a source tarball with `curl`/`wget` + `tar` instead. It is **safe to run repeatedly** — re-running updates an existing checkout in place and redeploys.

### Manual install

With git (re-run safe — clones the first time, updates thereafter):

```bash
git clone --depth 1 https://github.com/tadams1138/Pho.git Pho 2>/dev/null || { git -C Pho fetch --depth 1 origin main && git -C Pho reset --hard FETCH_HEAD; }
cd Pho
./install.sh              # prompts for ports, then builds and starts
# — or, to use the default ports without prompts —
docker compose up -d      # builds and starts Pho on 8931 / 8932
```

Without git (download and extract the source — re-extracting is safe to repeat):

```bash
curl -fsSL https://github.com/tadams1138/Pho/archive/refs/heads/main.tar.gz | tar -xz
cd Pho-main
./install.sh
```

- Admin UI: `http://localhost:8931` — create and manage mocks.
- Mock-serving surface: `http://localhost:8932` — point the system under test here; it receives your configured responses (or 404 when nothing matches).

To run on different ports without the installer, set them in a `.env` file next to `docker-compose.yml`:

```bash
echo -e "PHO_ADMIN_PORT=18931\nPHO_MOCK_PORT=18932" > .env
docker compose up -d
```

### Behind a reverse proxy

The admin UI works unchanged when a proxy mounts it under a sub-path (e.g. `https://host/Pho/`).
Every link it emits is relative to the page's `<base href>`, and that base comes from the request —
nothing in the app hardcodes a prefix. Tell it what the prefix is in one of two ways:

- **The proxy announces it** — forward `X-Forwarded-Prefix: /Pho` (alongside the usual
  `X-Forwarded-Proto` / `X-Forwarded-Host`). Nothing to configure in Pho. For nginx:

  ```nginx
  location /Pho/ {
      proxy_pass         http://pho-host:8931/;   # trailing slash: nginx strips the prefix
      proxy_set_header   X-Forwarded-Prefix /Pho;
      proxy_set_header   X-Forwarded-Proto  $scheme;
      proxy_set_header   X-Forwarded-Host   $host;
      proxy_http_version 1.1;                     # the UI is Blazor Server — it needs the WebSocket
      proxy_set_header   Upgrade    $http_upgrade;
      proxy_set_header   Connection "upgrade";
  }
  ```

- **Or configure it** — for a proxy that strips the prefix without saying so, set the sub-path in
  `.env` next to `docker-compose.yml` and redeploy (`/Pho/admin`, `Pho/admin`, and `/Pho/admin/` are
  all accepted):

  ```bash
  echo "PHO_PATH_BASE=/Pho/admin" >> .env
  docker compose up -d
  ```

  `install.sh` also prompts for it. This route covers a proxy that passes the prefix straight
  through as well.

**IIS URL Rewrite / ARR sends no `X-Forwarded-Prefix`**, so a rewrite like this one needs
`PHO_PATH_BASE=/Pho/admin`:

```xml
<rule name="AdminReverseProxy" stopProcessing="true">
  <match url="^admin/?(.*)$" />
  <action type="Rewrite" url="http://pho-host:8931/{R:1}" />
</rule>
```

(The alternative is teaching IIS to send the header — `<serverVariables><set name="HTTP_X_FORWARDED_PREFIX" value="/Pho/admin" /></serverVariables>` on the rule — but that also requires allow-listing the variable in `applicationHost.config`, so the environment variable is usually the shorter road.)

Only the admin surface is affected; a prefix never changes what the mock-serving port matches.

The SQLite database is stored on a named Docker volume and persists across restarts.

```bash
docker compose down       # stop, keep data
docker compose down -v    # stop and delete the data volume
```

### AI agents (MCP)

The admin port also serves an MCP endpoint at `/mcp`, under the same sub-path when Pho runs behind a reverse proxy (e.g. `https://host/Pho/mcp`). It has no authentication, like the admin UI, so keep Pho on a trusted network. Agents get tools for every admin UI action and read-only resources (`pho://tree`, `pho://stubs/{id}`, `pho://received-requests/{id}`, `pho://history`, `pho://export`). Changes an agent makes show up in the same undo/redo history as changes made in the UI. See F13 in [SPEC.md](SPEC.md).

### Backup and restore

Mock definitions can be **exported to a JSON file** from the web UI for backup, and **imported** to restore them into another instance. Received-request logs are not part of a backup. See F7 in [SPEC.md](SPEC.md).

## Local development

Requires the .NET 10 SDK.

```bash
dotnet test                          # run the full test suite
dotnet run --project src/Pho.Web     # run the app
```

- Admin UI: `http://localhost:8931` — create and manage mocks.
- Mock-serving surface: `http://localhost:8932` — point the system under test here.

The SQLite database (`pho.db`) is created on first run in the working directory.

Planned work is tracked in [TODO.md](TODO.md); the specification is [SPEC.md](SPEC.md) and agent/contributor guidance is in [AGENTS.md](AGENTS.md).
