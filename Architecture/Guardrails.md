# PayLink Architecture & Developer Guardrails

**Architecture Style:** Modular Monolith with Hexagonal (Clean) Architecture
**Communication:** In-Memory Events (MediatR) for Phase 1; RabbitMQ for Phase 2 (Async)
**Database:** Single PostgreSQL Database (ACID Transactions, No SAGAs)

This document is the source of truth for our mental model. It dictates how we write code, how modules interact, and the exact rules we must follow.

---

## 🧠 The Mental Model (Hexagonal Architecture)

We are using **Hexagonal Architecture** (Ports and Adapters). The business logic (Domain) is at the center and knows nothing about the outside world.

We will have exactly **4 standalone projects** in our Solution:

1. **`PayLink.Domain` (The Core):** 
Contains Entities (`Payment`, `Wallet`), Value Objects (`Money`), Enums, and **Interfaces/Ports** (`IWalletService`, `IBillerGateway`).
*STRICT RULE: No EF Core, no ASP.NET, no external NuGet packages. Pure C#.*

2. **`PayLink.Application` (The Orchestrator):**
Contains Use Cases, Command/Query Handlers (MediatR), and Cross-Cutting Behaviors. 
Orchestrates the flow by calling Domain interfaces. It does not know how the database works.

3. **`PayLink.Infrastructure` (The Adapters):**
Contains EF Core (`PayLinkDbContext`), Migrations, external HTTP clients (ElectroCo, AquaCo), and SMS providers.
Implements the interfaces defined in the Domain.

4. **`PayLink.Api` (The Presentation):**
Contains Controllers and Middleware. It maps HTTP requests to MediatR Commands/Queries.

---

## 🛑 The Golden Guardrails (Read Before Coding)

### 1. Module Boundaries (Strict Separation)

Modules (Wallet, Payments, Fees, etc.) are folders inside the 4 projects. 

* A module can **only** access the database tables it owns (see `modules.md`).
* Use the `internal` keyword on classes that shouldn't be seen outside the module. 
* If the `Payment` module needs wallet data, it calls `IWalletService`. It never queries the `WALLETS` or `LEDGER_ENTRIES` tables directly.

### 2. Single DB & ACID Transactions (No SAGAs)

We share one Postgres database. We do **NOT** use the SAGA pattern. We use standard ACID transactions. If a payment requires updating the `Payments` table AND the `Wallets` table, use EF Core's Unit of Work:

```csharp
using var transaction = await _dbContext.Database.BeginTransactionAsync();
// 1. Add Payment
// 2. Update Wallet / Add Ledger Entries
await _dbContext.SaveChangesAsync();
await transaction.CommitAsync();
```

If step 2 fails, step 1 automatically rolls back. 

### 3. Tactical DDD (Rich Domain Models)

Business logic and validation belong **inside the Entities**, not in the Services or Controllers.

* Entities must protect their own invariants. 
* **Example:** Do not do `if (wallet.Balance >= amount)` in the Application layer. Create a method `wallet.HoldFunds(amount)` inside the `Wallet` entity, do the validation there, and throw a `DomainException` if it fails.

### 4. Light CQRS (Reads vs Writes)

We separate how we read and write data, but we don't over-engineer it with Event Sourcing.

* **Writes (Commands):** Go through MediatR, load the Domain Entity, apply business rules, and save.
* **Reads (Queries):** Bypass the Domain entirely. Use EF Core `AsNoTracking()` (or Dapper) to select directly into a `DTO`. Never load an Entity just to display data.

### 5. Event-Driven Cross-Module Communication

Modules should not be tightly coupled. 

* **Phase 1 (Now):** When something important happens (e.g., a payment completes), the module publishes an in-memory event using `_mediator.Publish(new PaymentCompletedEvent(...))`. Other modules (like Notifications) subscribe to this event.
* **Phase 2 (Later):** If we have time, we replace the in-memory bus with RabbitMQ without changing the business logic.

### 6. Idempotency Everywhere (Cross-Cutting)

Network requests retry. We must never double-charge a customer.

* Every POST request that changes money or state must require an `Idempotency-Key` header.
* **Implementation:** We handle this globally using a MediatR Pipeline Behavior (`IdempotencyBehavior.cs`) in the Application layer. It intercepts requests, checks the `IDEMPOTENCY_KEYS` table, and blocks duplicates before they even hit the handler.

### 7. Financial Precision & Concurrency

* Never use `double` or `float` for money. Always use `decimal`.
* Apply rounding (Half-Up to 2 decimal places) immediately after calculating fees.
* **Hard Case #4 (Concurrency):** To prevent negative balances during concurrent payments, always use `SELECT FOR UPDATE` (row locking) in EF Core before checking the balance and deducting funds.

### 8. TDD & Test Coverage (Grading Requirement)

* Write the failing test FIRST, commit it, then write the code to make it pass. The TA will check the Git history.
* Domain and Application layers must have **>70% test coverage**. Do not test the database; mock the interfaces.

---

## 🚨 Hard Cases Cheat Sheet

Don't forget to write explicit automated tests for these:

* **#1 Idempotency:** Duplicate POST returns original result.
* **#2 Timeout:** ElectroCo takes 12s -> State becomes `Unknown`, money stays in `HELD`.
* **#3 Refusal:** AquaCo returns error -> State becomes `Failed -> Refunded`, money goes `HELD -> AVAILABLE`.
* **#4 Concurrency:** Two payments from same wallet -> One succeeds, one fails (Row Locking).
* **#5 SMS Down:** Payment completes, SMS retries 3 times then marks `Undelivered`.
* **#6 Duplicate Callback:** TopUpNet sends success twice -> Complete once, ignore second.
* **#7 Settlement Mismatch:** CSV says paid, DB says Failed -> Flag in `RECONCILIATION_ITEMS`.
* **#8 Modifiability:** ElectroCo changes API -> Only modify `ElectroCoAdapter`.