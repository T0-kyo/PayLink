# PayLink

A bill-payment and wallet backend for Egypt, built as a modular monolith with hexagonal modules on
.NET 10 and PostgreSQL 16. Customers pay utility bills from a wallet: the money is held, the biller is
called, and the result is committed to an append-only ledger. Four mock billers ship with the repo so
the whole system runs locally with no external accounts.

Course project for the Advanced Software Engineering year work.

---

## Quick start (two commands)

**Prerequisites**

- Docker Engine 24+ with Compose v2 (`docker compose version`). Docker Desktop on macOS/Windows is fine.
- `openssl` (preinstalled on macOS, Linux and WSL). If you don't have it, see the note below.
- Optional, only for the smoke test, the local dev loop or a database rollback: `curl`, `jq`, .NET 10 SDK.

```bash
# 1. Create your local .env from the template and generate a JWT signing key into it
{ grep -v '^Jwt__SigningKey=' .env.example; echo "Jwt__SigningKey=$(openssl rand -hex 32)"; } > .env

# 2. Build and start the API, PostgreSQL and the four mock billers
docker compose up --build
```

First run takes a few minutes (five .NET images to build). When it settles, the stack is up at:

| What | URL / port |
| --- | --- |
| API root (service banner) | http://localhost:8080/ |
| Health probe | http://localhost:8080/health |
| OpenAPI / Swagger UI | http://localhost:8080/swagger |
| PostgreSQL | `localhost:5433` (db `paylink_db`, user `paylink`) |
| Mock ElectroCo / AquaCo / TopUpNet / NetCo | http://localhost:5001 / :5002 / :5003 / :5004 |

**Why the key is a separate step.** `docker-compose.yml` declares
`Jwt__SigningKey: "${Jwt__SigningKey:?...}"`, so Compose stops with a clear message if the key is
missing. That is deliberate: the API must never start with a signing key that is committed to the
repository. Command 1 writes a fresh random 64-character key into your gitignored `.env`. Use a
different random value per machine, and never commit `.env`.

No `openssl`? Any local random string of 32+ characters works, for example in PowerShell:

```powershell
(Get-Content .env.example | Where-Object { $_ -notmatch '^Jwt__SigningKey=' }) + "Jwt__SigningKey=$([guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N'))" | Set-Content .env
```

Command 1 overwrites an existing `.env`. If you already have one, edit `Jwt__SigningKey` in it instead.

---

## Verify the stack is healthy

```bash
curl -s http://localhost:8080/health          # -> Healthy
curl -s http://localhost:8080/               # -> {"service":"paylink-core","status":"running"}
docker compose ps                             # -> 6 services, paylink-core and postgres healthy
```

Swagger UI at http://localhost:8080/swagger lists every endpoint. Click **Authorize** and paste the
`accessToken` from the login step below to call the protected routes.

---

## Smoke test: pay one bill end to end

Everything below is plain `curl`. Amounts are EGP. The `ELECTRO` biller is seeded by the database
migrations, and its fee rule (fixed 2.50) is seeded at startup.

The response bodies shown are the **expected** shapes, taken from the endpoint contracts on this
revision. They are not a recorded run: this walkthrough has not been exercised end to end against a
live stack here. Run it and compare before you quote a result anywhere.

**1. Register a customer** (public sign-up; accounts start at the Basic verification level):

```bash
curl -s -X POST http://localhost:8080/api/accounts-wallet/accounts \
  -H 'Content-Type: application/json' \
  -d '{"phone":"01000000001","name":"Sara Demo","password":"Passw0rd!"}'
# -> {"id":"<accountId>"}
```

**2. Log in** and keep the token (this step uses `jq`; without it, copy `accessToken` from the response by hand):

```bash
TOKEN=$(curl -s -X POST http://localhost:8080/api/accounts-wallet/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"phone":"01000000001","password":"Passw0rd!"}' | jq -r .accessToken)
```

**3. Read the account** to get the wallet id:

```bash
curl -s http://localhost:8080/api/accounts-wallet/accounts/<accountId> \
  -H "Authorization: Bearer $TOKEN"
# -> {"id":...,"walletId":"<walletId>",...,"verificationLevel":"Basic","isBlocked":false}
```

**4. Top up the wallet** (simulated card; `tok_declined` is the one token that always fails):

```bash
curl -s -X POST http://localhost:8080/api/accounts-wallet/wallets/<walletId>/top-ups \
  -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -H "Idempotency-Key: topup-$(date +%s)" \
  -d '{"amount":1000,"method":"Card"}'
# -> {"topUpId":...,"status":"Completed","failureReason":null}
```

**5. Bill inquiry** (amount, fee and total before paying):

```bash
curl -s -X POST http://localhost:8080/api/payments/inquiry \
  -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"billerCode":"ELECTRO","customerReference":"M-1001"}'
# -> {"billAmount":350.00,"fee":2.50,"total":352.50}
```

**6. Pay the bill** (the `Idempotency-Key` header is required):

```bash
curl -s -X POST http://localhost:8080/api/payments \
  -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -H 'Idempotency-Key: demo-pay-1' \
  -d '{"billerCode":"ELECTRO","customerReference":"M-1001","amount":350.00}'
# -> {"id":"<paymentId>","status":"Completed",...}
```

**7. Repeat step 6 unchanged.** Same `Idempotency-Key`, same request. A completed request is expected
to return the stored result and the same `id` rather than create a second payment (hard case 1).
Idempotency keys are scoped per payer account and limited to 59 characters. This covers a repeated
request after the first one finished; it is not a blanket guarantee for a retry after an interrupted or
ambiguous request. See [Known limitations](#known-limitations).

**8. Check the wallet** moved 352.50 from available to settled:

```bash
curl -s http://localhost:8080/api/accounts-wallet/wallets/<walletId>/balance -H "Authorization: Bearer $TOKEN"
```

Each mock can be told to fail on purpose so the hard cases can be reproduced by hand. The contracts
and the failure triggers are documented in [`Mocks/README.md`](Mocks/README.md).

---

## What runs in the stack

| Service | Role | Host port |
| --- | --- | --- |
| `paylink-core` | The API: eight modules, background workers, migrations on startup | 8080 |
| `postgres` | PostgreSQL 16, data in the `postgres_data` volume | 5433 |
| `mock-electroco` | REST/JSON electricity biller, immediate confirmation, settlement file | 5001 |
| `mock-aquaco` | SOAP-style XML over HTTP water biller, 2-4 s, rejects over-payment | 5002 |
| `mock-topupnet` | Async mobile top-up, answers `202` then calls back twice | 5003 |
| `mock-netco` | CSV batch internet biller | 5004 |

Inside the compose network the API reaches the billers at `http://mock-<name>:8080`, and the TopUpNet
callback points at `http://paylink-core:8080/api/billers/callback`. Both are set in
`docker-compose.yml`, so the container never depends on your host ports.

---

## Configuration

Configuration is layered: `appsettings.json` defaults, then environment variables (double underscore
for nesting), then your `.env`.

| Setting | Default | Notes |
| --- | --- | --- |
| `Jwt__SigningKey` | none | **Required**, 32+ characters. Startup fails without it. Generate locally, never commit. |
| `POSTGRES_PORT` | `5433` in `.env.example` | Host port for PostgreSQL. Keep `ConnectionStrings__DefaultConnection` in step with it for the non-Docker dev loop. |
| `CORE_API_PORT` | `8080` | Host port for the API. |
| `Database__ApplyMigrationsOnStartup` | `true` in compose | The API runs `MigrateAsync()` before seeders and workers start. |
| `FraudSettings__*` | 5 payments/minute, 5,000 / 30,000 EGP daily limits | Fraud thresholds, read from configuration, not code. |
| `Billers__*BaseUrl`, `Billers__TimeoutSeconds` | mocks on 5001-5004, 10 s | Live biller endpoints and the timeout that turns a payment `Unknown`. |
| `Reconciliation__RunHourLocal` | `01:00` Africa/Cairo | Nightly settlement run. |
| `AccountsWallet__BootstrapAdmin*` | empty | Set phone, name and password to seed one Admin account at startup. |
| `DemoSeed__*` | disabled | Funded demo accounts. Set `DemoSeed__Enabled=true` and fill the commented examples in `.env.example`; passwords go only in your local `.env`. |

Secrets belong in your gitignored `.env` or in .NET user-secrets, never in `appsettings.json`. The
repository ships no working credentials: the simulated card gateway accepts any token except the
configured `tok_declined`, and the mock billers keep state in memory only.

---

## Running without Docker (dev loop)

For fast iteration, keep PostgreSQL and the mocks in Docker and run the API from the SDK:

```bash
docker compose up -d postgres mock-electroco mock-aquaco mock-topupnet mock-netco
dotnet run --project Backend/PayLink.Host
```

`Program.cs` loads `.env` from the working directory upward (`DotNetEnv`), so the same file configures
both paths. `appsettings.json` points the billers at `localhost:5001-5004` and the callback at
`http://localhost:5144/api/billers/callback`, which matches the `http` launch profile. Swagger is then
at http://localhost:5144/swagger.

If `.env` is not being picked up for some reason, export the two required values for the shell session
instead. The connection string is read out of your own `.env`, so nothing secret is typed here:

```bash
export Jwt__SigningKey="$(openssl rand -hex 32)"
export ConnectionStrings__DefaultConnection="$(grep '^ConnectionStrings__DefaultConnection=' .env | cut -d= -f2-)"
dotnet run --project Backend/PayLink.Host
```

Keep that connection string exactly as your `.env` holds it; if you changed `POSTGRES_PORT`, the string
has to match.

---

## Tests, lint and coverage

```bash
dotnet restore Backend/Backend.slnx
dotnet format Backend/Backend.slnx --verify-no-changes --no-restore   # the same lint gate CI runs
dotnet build Backend/Backend.slnx -c Release --no-restore
dotnet test Backend/Backend.slnx -c Release --no-build --collect:"XPlat Code Coverage" --results-directory ./coverage
```

The unit-test project holds the domain and application tests (payment state machine, fraud chain, fee
strategies, wallet ledger, idempotency behavior, biller adapters, notifications, reconciliation), with
one or more tests per hard case in the brief. Coverage lands in
`coverage/**/coverage.cobertura.xml`. What is and is not covered end to end is listed under
[Known limitations](#known-limitations).

---

## Continuous integration

`.github/workflows/ci.yml` runs on every push and pull request to `main`:

1. **Build, lint, test, coverage**: restore, `dotnet format --verify-no-changes`, Release build, tests
   with XPlat coverage, coverage file uploaded as the `code-coverage-report` artifact.
2. **Build Docker image**: builds `Backend/Dockerfile`.
3. **Verify Docker Compose stack**: `docker compose up -d --build` with an ephemeral
   `Jwt__SigningKey`, polls `http://localhost:8080/health`, prints logs and fails if the stack does not
   come up, then tears it down with `docker compose down -v`.

The pipeline proves the system builds, tests and starts. It does not run the payment flow, and it does
not deploy: deployment is the local Compose step below.

---

## Deploy locally and roll back

**Deploy** (on a machine with Docker, on the commit you want to grade):

```bash
git fetch origin && git checkout main && git pull
docker compose up -d --build
curl -sf http://localhost:8080/health && echo " deployed"
```

Migrations run automatically during startup, so the database is brought to the schema of that commit
before the API starts serving.

**Roll back** the application:

```bash
git checkout <last-good-sha>          # or: git revert <bad-sha> on main and let the pipeline re-run
docker compose up -d --build
curl -sf http://localhost:8080/health
```

**Rollback caveat: the database.** EF Core migrations are applied forward only, and the compose stack
sets `Database__ApplyMigrationsOnStartup=true`. Reverting the image therefore does **not** revert the
schema: an older build can start against a newer schema and fail at the first query. Handle it in this
order:

1. **Forward fix, usually the safest.** Add a new migration that corrects the problem and ship it. It
   avoids running a down-migration against rows that already exist. If the bad change cannot be
   corrected forward, take a database dump first and then choose between 2 and 3 depending on what you
   have: a verified backup, or a migration whose `Down` you have actually read.
2. **Migrate down.** With the .NET 10 SDK and `dotnet-ef` installed:
   `dotnet ef migrations list --project Backend/PayLink.Host --startup-project Backend/PayLink.Host`
   then
   `dotnet ef database update <PreviousMigration> --project Backend/PayLink.Host --startup-project Backend/PayLink.Host`.
   Check the `Down` of every migration you would reverse before running it. The most recent one
   (`UpdateElectroCoApiVersionToV2`) is data-only and its `Down` restores the ElectroCo catalog row to
   `v1`; several earlier migrations drop their tables and the rows in them.
3. **Restore from a dump**, if you have one you trust, when the schema change cannot be reversed in
   place.
4. `docker compose down -v` deletes the `postgres_data` volume and every row with it. Use it to reset a
   developer machine, never as a rollback on data you care about.

After any rollback, re-run the health probe and the smoke test above before telling anyone the system is
back.

---

## Repository layout

```
Backend/
  PayLink.Host/          composition root: Program.cs, DbContext, migrations, JWT, outbox and
                         cleanup workers, idempotency behavior, exception middleware
  Modules/
    PayLink.AccountsWallet/     accounts, verification, wallet, ledger, holds, top-ups
    PayLink.BillerCatalog/      billers, limits, required input fields
    PayLink.PaymentProcessing/  payment lifecycle, orchestration, fraud chain, refunds
    PayLink.BillerIntegration/  one adapter per biller, timeouts, callbacks, v2 signing
    PayLink.FeesCommissions/    fee strategies and agent commissions
    PayLink.Notifications/      SMS/email/push with retries and templates
    PayLink.Reconciliation/     settlement files, discrepancies
    PayLink.Audit/              append-only audit log
  PayLink.Contracts/     the only way modules talk to each other
  PayLink.Shared/        Money, base exceptions, primitives
  Tests/                 unit tests (domain and application) and the integration test project
Mocks/                   the four biller simulators, each with its own Dockerfile
docs/                    requirements, design, ADRs, architecture notes, patterns, prompt log, change request
docker-compose.yml       API + PostgreSQL + four billers
```

Module boundaries, table ownership and the rules a pull request must respect are in
[`docs/architecture/guardrails.md`](docs/architecture/guardrails.md) and
[`docs/architecture/modules.md`](docs/architecture/modules.md).

---

## Documentation

| Document | Contents |
| --- | --- |
| [`docs/requirements.md`](docs/requirements.md) | Requirements pack: stories with acceptance criteria, non-functional targets |
| [`docs/design/`](docs/design/) | Use case, domain class, sequence, state and ER diagrams (PlantUML sources) |
| [`docs/adr/`](docs/adr/) | Architecture decision records: style, module communication, data ownership, eventing |
| [`docs/architecture/`](docs/architecture/) | Module map, guardrails, mental model, biller-call trade-off |
| [`docs/design-patterns.md`](docs/design-patterns.md) | Pattern catalogue with the mapping table and per-pattern critiques |
| [`docs/prompt-log.md`](docs/prompt-log.md) | AI prompt log with verdicts |
| [`docs/changes/electroco-v2.md`](docs/changes/electroco-v2.md) | ElectroCo API v2 change request and the exact files it touched |
| [`Mocks/README.md`](Mocks/README.md) | Mock biller contracts and the failure triggers for the hard cases |

> **TODO (team):** add the demo video link and the final report PDF location here before submitting,
> and fill in the roles table below.

---

## Known limitations

Honest status of the commit this README ships with:

- **Payment lookup by reference (FR-20)** is not exposed as an endpoint yet. There is no
  `GET /api/payments/{reference}` route.
- **Integration tests** are not written: `Backend/Tests/PayLink.IntegrationTests` still contains only
  the template test. The hard cases are covered by unit tests with fakes, not by tests against a live
  API and database.
- **Retries after an ambiguous failure are not fully safe.** `IdempotencyBehavior` clears its
  `Started` record on any handler exception, including cancellation and unexpected failures, so a retry
  with the same key after an uncertain outcome can still create a second payment. Duplicate protection
  holds for a repeated completed request, not across an interrupted one.
- **Coverage** is collected and uploaded by CI but not printed or enforced against the 70% target, and
  the 100 payments/second throughput target has not been measured.
- **Admin-editable limits (FR-24)** are partial: fee rules are editable at runtime through
  `/api/fees-commissions/fee-rules`, but fraud and daily limits come from `FraudSettings` and need a
  restart.
- **Daily totals (FR-28)** have no endpoint: payments, fees, commissions and failures per biller are not
  aggregated anywhere.
- **Deployment** is the local Compose step above, run by hand. The pipeline builds and health-checks the
  stack on every push but does not deploy it.
