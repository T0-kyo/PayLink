# PayLink Modules Definition & Table Ownership

This document defines the strict business boundaries, code locations, and database table ownership for all modules in the PayLink system. 

**Rule:** A module is the sole owner of its tables. Other modules must interact with it via Interfaces (Ports) or Events, never by direct database queries.

---

## 1. Accounts & Wallet Module
**Definition:** Manages customer/agent identities, verification levels, and the financial ledger. It is the single source of truth for money in the system.
**Backend Area:** 
*   `PayLink.Domain/Accounts` & `PayLink.Domain/Wallet`
*   `PayLink.Application/Wallet` (Commands/Queries)
*   `PayLink.Infrastructure/Persistence`

**Owned Tables (4):**
*   `ACCOUNTS`: User identity, role (Customer/Agent/Support/Admin), verification level, block status.
*   `WALLETS`: The money container (One per Account). No balance stored here.
*   `LEDGER_ENTRIES`: Append-only log of all money movements (Available, Held, System Accounts).
*   `TOPUPS`: Record of wallet top-up attempts (Card/Agent cash).

**Key Logic:** Calculates balances strictly by summing `LEDGER_ENTRIES`. Uses database locks (`SELECT FOR UPDATE`) to ensure zero negative balances during concurrent requests. 

## 2. Biller Catalog Module
**Definition:** The source of truth for supported billers, their services, and configuration. 
**Backend Area:** 
*   `PayLink.Domain/Billers`
*   `PayLink.Application/Billers`

**Owned Tables (2):**
*   `BILLERS`: Utility companies (ElectroCo, AquaCo, etc.), protocol (REST/SOAP/CSV), and API versions.
*   `BILLER_SERVICES`: Specific services, min/max limits (5 EGP - 10,000 EGP), and required input fields (meter number, phone number).

**Key Logic:** Provides the dynamic configuration for the frontend and validates inputs before a payment is attempted. Admin CRUD operations happen here.

## 3. Payment Processing Module
**Definition:** The central orchestrator. It manages the strict state machine, enforces idempotency, handles timeouts, and orchestrates the refund workflow.
**Backend Area:** 
*   `PayLink.Domain/Payments` & `PayLink.Domain/Refunds`
*   `PayLink.Application/Payments` (Commands/Queries)

**Owned Tables (3):**
*   `PAYMENTS`: The payment state, bill amount, fee amount, total, biller reference, and retry counters.
*   `IDEMPOTENCY_KEYS`: Deduplication record for incoming requests (and TopUpNet callbacks).
*   `REFUND_REQUESTS`: Workflow for customer refund requests of a *Completed* payment -> support approval.

**Key Logic:** Implements the **State Pattern** (`Initiated -> FundsHeld -> SentToBiller -> Completed/Failed/Unknown`). It does NOT calculate fees or move money itself; it coordinates the other modules to do so.

## 4. Biller Integration Module
**Definition:** The Adapters that translate our internal requests into the external protocols of the billers.
**Backend Area:** 
*   `PayLink.Infrastructure/Billers`

**Owned Tables (0):** 
*   *(Stateless code)*

**Key Logic:** Implements the **Adapter Pattern** (ElectroCo REST, AquaCo SOAP, TopUpNet Async) and the **Factory Pattern** (to return the correct adapter based on the Biller Catalog). Handles the 10-second timeout and maps external errors to internal domain exceptions.

## 5. Fees & Commissions Module
**Definition:** Calculates PayLink's revenue (service fees) and agent earnings (commissions) based on dynamic rules.
**Backend Area:** 
*   `PayLink.Domain/Fees`
*   `PayLink.Application/Fees`

**Owned Tables (2):**
*   `FEE_RULES`: Configuration for Fixed (2.50 EGP), Percentage (1.5%), Tiered (Internet), and Promotions.
*   `COMMISSIONS`: Record of the 40% cut owed to agents for completed payments.

**Key Logic:** Implements the **Strategy Pattern** to calculate fees dynamically based on the biller and active promotions. Snapshots the fee on the `PAYMENTS` table so historical records are immutable.

## 6. Fraud & Limits Module (Extra)
**Definition:** Protects the system from abuse, velocity attacks, and limit breaches before funds are held.
**Backend Area:** 
*   `PayLink.Application/Fraud`

**Owned Tables (1):**
*   `LIMIT_RULES`: Configurable limits (Daily 5,000/30,000; Velocity 5 payments/60s; block duration 10 mins).

**Key Logic:** Implements the **Chain of Responsibility** pattern. It checks `ACCOUNTS` status, daily limits (reading `PAYMENTS`), and velocity rules. Returns a pass/fail decision to the Payment module.

## 7. Notifications Module
**Definition:** Handles asynchronous customer communication (SMS/Push) ensuring reliable delivery.
**Backend Area:** 
*   `PayLink.Domain/Notifications`
*   `PayLink.Application/Notifications`
*   `PayLink.Infrastructure/Notifications` (SMS Provider)

**Owned Tables (1):**
*   `NOTIFICATIONS`: Delivery tracking, retry counts, and status (Pending, Delivered, Undelivered).

**Key Logic:** Listens for `PaymentCompletedEvent` and `PaymentFailedEvent` via MediatR (Phase 1) / RabbitMQ (Phase 2). Retries failed messages 3 times before marking them as Undelivered (Hard Case #5).

## 8. Reconciliation Module (Extra)
**Definition:** Verifies that our internal financial state matches the biller's external settlement files.
**Backend Area:** 
*   `PayLink.Domain/Reconciliation`
*   `PayLink.Application/Reconciliation`

**Owned Tables (3):**
*   `SETTLEMENT_FILES`: Metadata of the uploaded CSV files.
*   `SETTLEMENT_LINES`: The parsed rows from the biller's claim.
*   `RECONCILIATION_ITEMS`: The mismatches/differences flagged for support review.

**Key Logic:** Runs asynchronously (Phase 2). Matches lines against the `PAYMENTS` table using the biller's reference. Flags Hard Case #7 (e.g., Settlement says paid, PayLink says Failed). **It does NOT alter payment states automatically.**

## 9. Audit Module (Cross-Cutting)
**Definition:** Append-only record of all administrative actions and critical system events for regulatory compliance.
**Backend Area:** 
*   `PayLink.Domain/Audit`
*   `PayLink.Application/Audit`

**Owned Tables (1):**
*   `AUDIT_LOGS`: Who did what, when, and why (e.g., Admin blocked account, System transitioned payment to Unknown).

**Key Logic:** Used by all modules. If a Fee Rule changes, an Audit Log is written. If Support approves a Refund, an Audit Log is written. It also stores the payment state transition history. 

---

### Table Ownership Summary (Total: 17 Tables)
1. **Accounts & Wallet:** `ACCOUNTS`, `WALLETS`, `LEDGER_ENTRIES`, `TOPUPS` (4)
2. **Biller Catalog:** `BILLERS`, `BILLER_SERVICES` (2)
3. **Payment Processing:** `PAYMENTS`, `IDEMPOTENCY_KEYS`, `REFUND_REQUESTS` (3)
4. **Biller Integration:** *(None - Code Only)* (0)
5. **Fees & Commissions:** `FEE_RULES`, `COMMISSIONS` (2)
6. **Fraud & Limits:** `LIMIT_RULES` (1)
7. **Notifications:** `NOTIFICATIONS` (1)
8. **Reconciliation:** `SETTLEMENT_FILES`, `SETTLEMENT_LINES`, `RECONCILIATION_ITEMS` (3)
9. **Audit:** `AUDIT_LOGS` (1)

**Total Tables = 17** (100% coverage of the ER Diagram, no tables left behind).