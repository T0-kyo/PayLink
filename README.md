# PayLink

PayLink is a bill-payment and digital wallet backend for Egypt built with .NET 10 and PostgreSQL 16 as a hexagonal modular monolith. Customers top up a wallet, inquire about utility bills, and pay across four mock billers (electricity, water, mobile top-up, internet) with holds, idempotency, notifications, audit logs, and nightly reconciliation.

---

## Quick Start

**Prerequisites:** Docker Engine / Docker Desktop with Compose v2.

1. Copy the example environment file and replace the fake `Jwt__SigningKey` value in `.env` with your own random string (32+ characters):

   ```bash
   cp .env.example .env
   ```

2. Start the full stack:

   ```bash
   docker compose up -d --build
   ```

3. Open Swagger UI to explore and test the API:

   - **Swagger UI:** http://localhost:8080/swagger
   - **Health check:** http://localhost:8080/health (returns `Healthy`)

To call protected endpoints in Swagger:
1. Register a customer via `POST /api/accounts-wallet/accounts` (starts as `Basic`).
2. Log in via `POST /api/accounts-wallet/auth/login` and copy `accessToken`.
3. Click **Authorize** in Swagger and paste the token.
4. Top up your wallet (`POST /api/accounts-wallet/wallets/{walletId}/top-ups`), inquire a bill (`POST /api/payments/inquiry`), and pay it (`POST /api/payments` with an `Idempotency-Key` header).

---

## Services & Ports

| Service | Purpose | URL / Port |
| --- | --- | --- |
| `paylink-core` | Main API (8 modules, migrations on startup, background workers) | http://localhost:8080 |
| `postgres` | PostgreSQL 16 (`postgres_data` volume) | `localhost:5433` |
| `mock-electroco` | Electricity biller (REST JSON v2, piasters, `X-Signature`, settlement CSV) | http://localhost:5001 |
| `mock-aquaco` | Water biller (SOAP XML over HTTP, 2–4 s) | http://localhost:5002 |
| `mock-topupnet` | Mobile top-up (async `202` + duplicate callback) | http://localhost:5003 |
| `mock-netco` | Internet biller (daily CSV batch) | http://localhost:5004 |

Mock failure triggers and contracts are documented in [`Mocks/README.md`](Mocks/README.md).

---

## Key Configuration

Secrets live in your gitignored `.env` (copied from `.env.example`), never in `appsettings.json`.

- `Jwt__SigningKey` — **required**, 32+ characters (replace the fake placeholder in `.env`).
- `Billers__ElectroCoSigningSecret` — optional override shared by both `paylink-core` and `mock-electroco` (defaults to `electroco-v2-dev-secret`).
- `FraudSettings__*` — velocity and daily limits (5/min, 5,000 / 30,000 EGP). Admins can also update these at runtime via `PUT /api/admin/limits` (FR-24).
- `AccountsWallet__BootstrapAdmin*` — optional Admin seed account credentials.
- `DemoSeed__Enabled` — set `true` and fill passwords in `.env` to seed funded demo accounts.

---

## Local Development (Without Docker for API)

```bash
docker compose up -d postgres mock-electroco mock-aquaco mock-topupnet mock-netco
dotnet run --project Backend/PayLink.Host
```

Swagger is then available at http://localhost:5144/swagger.

---

## Tests & Lint

```bash
dotnet restore Backend/Backend.slnx
dotnet format Backend/Backend.slnx --verify-no-changes --no-restore
dotnet build Backend/Backend.slnx -c Release --no-restore
dotnet test Backend/Backend.slnx -c Release --no-build --collect:"XPlat Code Coverage" --results-directory ./coverage
```

- **Unit tests:** `Backend/Tests/PayLink.UnitTests` (domain rules, state machine, fraud chain, fee strategies, idempotency, adapters, notifications, reconciliation, audit).
- **Integration tests:** `Backend/Tests/PayLink.IntegrationTests` (`WebApplicationFactory` covering hard cases #1–#7 plus FR-20 and FR-24 using EF Core InMemory and fake external biller/settlement gateways).

---

## Deploy & Roll Back (Local Compose)

**Deploy:**
```bash
git checkout main && git pull
docker compose up -d --build
curl -sf http://localhost:8080/health
```

**Roll back:**
```bash
git checkout <last-good-sha>
docker compose up -d --build
curl -sf http://localhost:8080/health
```

> EF Core migrations run forward automatically at startup. For schema rollbacks, prefer a forward-fix migration or restore from a database backup. `docker compose down -v` wipes all database data (use only for a clean reset).

---

## Documentation

| Document | Contents |
| --- | --- |
| [`docs/requirements.md`](docs/requirements.md) | Requirements, user stories (FR-1–FR-28), NFRs, decisions log |
| [`docs/design/`](docs/design/) | PlantUML diagrams (use case, class, sequence, state, ER) |
| [`docs/adr/`](docs/adr/) | Architecture decision records (001–004) |
| [`docs/architecture/`](docs/architecture/) | Module map, guardrails, mental model, biller-call trade-off |
| [`docs/design-patterns.md`](docs/design-patterns.md) | Five documented design patterns with code and critiques |
| [`docs/prompt-log.md`](docs/prompt-log.md) | Phase 1 & Phase 2 AI prompt log |
| [`docs/changes/electroco-v2.md`](docs/changes/electroco-v2.md) | ElectroCo API v2 change request and file scope |
| [`docs/deployment-comparison.md`](docs/deployment-comparison.md) | Local Compose vs. cloud VM vs. managed containers |

> **Video Link:** https://drive.google.com/drive/folders/1Umo-H5DHZZhgYFnt-TOMQTBEl5dcHDt8?usp=sharing

---

## Known Limitations

- **Integration test DB:** `PayLink.IntegrationTests` uses EF Core InMemory so CI runs without PostgreSQL; PostgreSQL-specific behavior (unique index constraints, optimistic concurrency SQL, migrations) is covered by unit tests and the Compose health check in CI.
- **Idempotency across uncertain failures:** `IdempotencyBehavior` deletes the `Started` record on `BaseException` (business/domain failures before commit) and **keeps** it on unexpected exceptions (timeouts, crashes) until expired by `DatabaseCleanupService`, preventing blind double-charges. Stale reclaim after `StaleProcessingMinutes` should still be treated with care if an outcome is uncertain.
- **Daily totals (FR-28):** No aggregation endpoint is implemented yet.
- **CI:** Collects and uploads coverage XML on every push/PR and verifies Docker Compose health, but does not enforce a coverage threshold gate or run a self-hosted local deploy job.
