# PayLink Modules & Table Ownership

This document defines exactly what each module is responsible for and which database tables it owns. 
**A module can ONLY query or modify tables it owns.** Cross-module data access must go through interfaces in `PayLink.Contracts`.

| Module | Responsibilities | Owned Tables |
| :--- | :--- | :--- |
| **Accounts & Wallet** | Identities, verification levels, Ledger (balances, holds, releases), wallet top-ups. | `ACCOUNTS`, `WALLETS`, `LEDGER_ENTRIES`, `TOPUPS` |
| **Biller Catalog** | The source of truth for billers, their services, min/max limits, and required inputs. | `BILLERS`, `BILLER_SERVICES` |
| **Payment Processing** | Central orchestrator, state machine, refund requests workflow, and idempotent payment processing. | `PAYMENTS`, `REFUND_REQUESTS` |
| **Biller Integration** | Adapters (REST, SOAP, async callbacks), timeout handling, and response mapping. *(Stateless code)* | *(None)* |
| **Fees & Commissions** | Fee strategies (fixed, percentage, tiered, promotional) and agent commission calculations. | `FEE_RULES`, `COMMISSIONS` |
| **Fraud & Limits** | Chain of Responsibility for blocked accounts, velocity checks, and daily limits. | `LIMIT_RULES` |
| **Notifications** | SMS/Push dispatch, templates, and retry logic. | `NOTIFICATIONS` |
| **Reconciliation** | Comparing settlement files with internal payments and flagging discrepancies. | `SETTLEMENT_FILES`, `SETTLEMENT_LINES`, `RECONCILIATION_ITEMS` |
| **Audit** | Append-only log of all critical admin and system actions. | `AUDIT_LOGS` |

## Infrastructure Tables (Owned by Host)
These tables are managed by the Core Infrastructure and are shared across the system. Modules do not create or manage them directly.
*   `OUTBOX_MESSAGES`: The persistent queue for integration events.
*   `IDEMPOTENCY_KEYS`: Deduplication records for idempotent commands.

## Integration Status Notes
*   **Accounts & Wallet → Payment Processing & Fees/Commissions:** Wired to the real `WalletService` (`IWalletService`, `IWalletCreditService`), `FeeCalculator` (`IFeeCalculator`), and `AccountLookupService` (`IAccountLookupService`, returning `AccountId`, `WalletId`, `Role`, `IsBlocked`, `IsVerified`). `StubWallet` and `StubFeeCalculator` registrations have been removed from `PaymentProcessingModule`.
*   **Accounts & Wallet → Notifications contact lookup:** Wired to the real `AccountContactService` (`IAccountContactService`), registered before `AddNotifications` so `TryAddScoped` in `NotificationsModule` no longer activates `StubAccountContactService`. Returns the real `Account.Phone` for SMS; `DeviceToken` and `EmailAddress` return `null` until those columns are added to the `Account` aggregate (so Push/Email cleanly mark themselves undelivered instead of faking addresses).
*   **Endpoint Authorization:** Host uses JWT Bearer auth with an authenticated fallback policy (`FallbackPolicy`). Anonymous exceptions are explicitly marked with `.AllowAnonymous()`: `GET /health`, `GET /`, `POST /api/accounts-wallet/auth/login`, `POST /api/accounts-wallet/accounts` (public customer self-registration), `GET /api/billers` (FR-7 public catalog), and `POST /api/billers/callback` (FR-14 external asynchronous webhook callback from TopUpNet). Admin/staff routes (`/api/admin/billers`, `/api/audit`, `/api/notifications`, `/api/reconciliation`, `/api/refunds/{id}/review`) enforce `AdminOnly` or `Staff` and derive actor identity strictly from `ICurrentUser` rather than `X-Actor-Account-Id`.
*   **Migrations:** `docker-compose.yml` enables `Database__ApplyMigrationsOnStartup=true`, so `PayLink.Host` runs `db.Database.MigrateAsync()` before hosted seeders and background workers start.