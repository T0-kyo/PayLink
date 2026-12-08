# 2. Data Ownership & Transactions: Shared Database (ACID) vs. Database per Module (SAGA)

## Status
Accepted

## Context
Our Modular Monolith is divided into distinct business modules (Wallet, Payment Processing, Billers, etc.). A single user action—like paying a bill—requires modifying data across multiple modules (debiting the Wallet, creating a Payment record, logging an Audit entry).

We need to decide how data is owned and how distributed transactions are managed to satisfy the NFR for **"Zero double charges and zero negative balances."**

## Options Considered

### Option A: Database per Module (SAGA Pattern)
Each module owns its own isolated database (e.g., a separate Postgres database for Wallet and another for Payments). Modules communicate via events, and we use the SAGA pattern to handle distributed transactions. If the Wallet debit fails, a compensating transaction cancels the Payment.
*   **Pros:** Absolute module isolation. The database schema for one module cannot affect another.
*   **Cons:** **Eventual Consistency.** There is a window of time where a payment is marked as created but the wallet hasn't been debited yet. If the server crashes during this window, the system is left in an inconsistent state. Implementing SAGA (compensating events, retries, rollbacks) is highly complex and error-prone.

### Option B: Single Shared Database (ACID Transactions)
All modules share a single PostgreSQL database instance, but they strictly own their respective tables (e.g., the Wallet module only touches `WALLETS` and `LEDGER_ENTRIES`). We use a shared `IApplicationDbContext` (Unit of Work) to save changes.
*   **Pros:** **Immediate Consistency (ACID).** When a payment is made, the wallet deduction and the payment creation happen in a single SQL `BEGIN TRANSACTION ... COMMIT` block. If one fails, both fail. The database is always in a valid state.
*   **Cons:** The database is a single point of failure. Modules are logically separated, but physically coupled to the same connection string.

## Decision
We chose **Option B: Single Shared Database with ACID Transactions**.

For a financial system like PayLink, we cannot tolerate the eventual consistency of the SAGA pattern. Money cannot be "in limbo." By sharing a database, EF Core's Unit of Work (`IApplicationDbContext`) guarantees that cross-module operations are atomic. 

To prevent the database from becoming a "big ball of mud," we enforce strict logical boundaries: a module's code can only query the tables it owns. If it needs another module's data, it must call a synchronous interface (e.g., `IWalletService`).

## Consequences
*   **Positive:** We guarantee 100% financial correctness. Cross-module transactions are handled automatically by EF Core and Postgres.
*   **Negative:** We cannot scale the database writes horizontally (e.g., a separate database for Payments and Wallet).
*   **Mitigation:** For Phase 1 and 2, a single Postgres instance is more than capable of handling the load. If we needed to scale in the future, we would use Read Replicas for Queries (CQRS), while keeping the single Write database.