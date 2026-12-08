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