# PayLink Modules & Table Ownership

This document defines exactly what each module is responsible for and which database tables it owns. 
**A module can ONLY query or modify tables it owns.** Cross-module data access must go through interfaces in `PayLink.Contracts`.

| Module | Responsibilities | Owned Tables |
| :--- | :--- | :--- |
| **Accounts & Wallet** | Identities, verification levels, Ledger (balances, holds, releases), wallet top-ups. | `accounts`, `wallets`, `ledger_entries`, `topups` |
| **Biller Catalog** | The source of truth for billers, their min/max limits and required inputs (kept as a JSON column on the biller, not a table of its own). | `billers` |
| **Payment Processing** | Central orchestrator, state machine, refund requests workflow, idempotent payment processing, and the fraud chain (blocked account, velocity, daily limit) whose thresholds come from `FraudSettings`. | `payments`, `refund_requests` |
| **Biller Integration** | Adapters (REST, SOAP, async callbacks), timeout handling, request signing, and response mapping. *(Stateless code)* | *(None)* |
| **Fees & Commissions** | Fee strategies (fixed, percentage, tiered, promotional) and agent commission calculations. | `fee_rules`, `commissions` |
| **Notifications** | SMS/Email/Push dispatch, templates, and retry logic. | `notifications` |
| **Reconciliation** | Comparing settlement files with internal payments and flagging discrepancies. | `settlement_files`, `settlement_lines`, `reconciliation_items` |
| **Audit** | Append-only log of all critical admin and system actions. | `audit_entries` |

## Infrastructure Tables (Owned by Host)
These tables are managed by the Core Infrastructure and are shared across the system. Modules do not create or manage them directly.
*   `OutboxMessages`: the persistent queue for integration events (EF default naming; the entity has no explicit `ToTable`).
*   `IdempotencyRecords`: deduplication records for idempotent commands (same default naming).

Fraud is not a module of its own: the chain of responsibility lives in `PayLink.PaymentProcessing/Domain/Fraud` and its thresholds are configuration (`FraudSettings`), so there is no limits table.

## Integration Status Notes
*   **Accounts & Wallet → Payment Processing & Fees/Commissions:** Wired to the real `WalletService` (`IWalletService`, `IWalletCreditService`), `FeeCalculator` (`IFeeCalculator`), and `AccountLookupService` (`IAccountLookupService`, returning `AccountId`, `WalletId`, `Role`, `IsBlocked`, `IsVerified`). `StubWallet` and `StubFeeCalculator` registrations have been removed from `PaymentProcessingModule`.
*   **Accounts & Wallet → Notifications contact lookup:** Wired to the real `AccountContactService` (`IAccountContactService`), registered before `AddNotifications` so `TryAddScoped` in `NotificationsModule` no longer activates `StubAccountContactService`. Returns the real `Account.Phone` for SMS; `DeviceToken` and `EmailAddress` return `null` until those columns are added to the `Account` aggregate (so Push/Email cleanly mark themselves undelivered instead of faking addresses).
*   **Endpoint Authorization:** Host uses JWT Bearer auth with an authenticated fallback policy (`FallbackPolicy`). Anonymous exceptions are explicitly marked with `.AllowAnonymous()`: `GET /health`, `GET /`, `POST /api/accounts-wallet/auth/login`, `POST /api/accounts-wallet/accounts` (public customer self-registration), `GET /api/billers` (FR-7 public catalog), and `POST /api/billers/callback` (FR-14 external asynchronous webhook callback from TopUpNet). Admin/staff routes (`/api/admin/billers`, `/api/audit`, `/api/notifications`, `/api/reconciliation`, `/api/refunds/{id}/review`) enforce `AdminOnly` or `Staff` and derive actor identity strictly from `ICurrentUser` rather than `X-Actor-Account-Id`.
*   **Migrations:** `docker-compose.yml` enables `Database__ApplyMigrationsOnStartup=true`, so `PayLink.Host` runs `db.Database.MigrateAsync()` before hosted seeders and background workers start.

## API Surface by Module

Every route below exists in the tree today. `AllowAnonymous` marks the only endpoints that do not need a
Bearer token; the rest are `Authenticated`, `Staff` or `AdminOnly`.

| Module | Route | Notes |
| :--- | :--- | :--- |
| Host | `GET /`, `GET /health`, `/swagger` | liveness and the OpenAPI UI, anonymous |
| Accounts & Wallet | `POST /api/accounts-wallet/auth/login` | anonymous, returns the access token |
| Accounts & Wallet | `POST /api/accounts-wallet/accounts` | anonymous, customer self-registration |
| Accounts & Wallet | `POST /api/accounts-wallet/accounts/privileged` | admin, staff/agent accounts |
| Accounts & Wallet | `GET /api/accounts-wallet/accounts/{id}`, `POST /{id}/verify`, `POST /{id}/block`, `POST /{id}/unblock` | staff or the owner, per route policy |
| Accounts & Wallet | `GET /api/accounts-wallet/wallets/{id}/balance`, `GET /{id}/transactions`, `POST /{id}/top-ups` | owner or staff |
| Biller Catalog | `GET /api/billers` | anonymous, the public catalog (FR-7) |
| Biller Catalog | `GET/POST /api/admin/billers`, `PUT /api/admin/billers/{id}` | admin |
| Payment Processing | `POST /api/payments/inquiry` | authenticated customer |
| Payment Processing | `POST /api/payments` | authenticated customer, requires the `Idempotency-Key` header |
| Payment Processing | `POST /api/payments/{id}/refund` | customer or agent |
| Payment Processing | `POST /api/refunds/{id}/review` | staff |
| Biller Integration | `POST /api/billers/callback` | anonymous by design: external biller webhook (FR-14) |
| Fees & Commissions | `GET/POST /api/fees-commissions/fee-rules`, `PUT /fee-rules/{id}` | admin |
| Fees & Commissions | `GET /api/fees-commissions/calculate`, `GET /commissions` | authenticated / staff |
| Notifications | `GET /api/notifications` | staff; `GET /dev/fake-providers`, `PUT /dev/fake-providers` exist in Development only |
| Reconciliation | `POST /api/reconciliation/run`, `GET /reports`, `GET /discrepancies` | staff |
| Audit | `GET /api/audit` | staff, filterable by action, entity, actor and time range |
