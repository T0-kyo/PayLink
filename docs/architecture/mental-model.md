# PayLink Mental Model & Architecture

**Architecture Style:** Modular Monolith with Hexagonal (Clean) Architecture
**Database:** Single PostgreSQL Database (ACID Transactions, No SAGAs)
**Communication:** MediatR (CQRS & Events) + Outbox Pattern.

## 1. The 4 Core Projects
Our solution is divided into exactly 4 source projects to ensure strict boundaries and testability:
1. **`PayLink.Shared`**: Pure C# primitives (`Money`, `BaseEntity`, `BaseException`). Zero external dependencies.
2. **`PayLink.Contracts`**: The public face of our modules. Contains Interfaces/Ports (`IWalletService`, `IFeeCalculator`) and Integration Events (`PaymentCompletedEvent`).
3. **`PayLink.Modules.*`**: The business logic. Each module is a standalone Class Library containing its own internal Hexagonal layers.
4. **`PayLink.Host`**: The executable Web API. Wires everything together, holds the `PayLinkDbContext` (Unit of Work), and runs background services.

## 2. Anatomy of a Module (Hexagonal Layers)
Every module (e.g., `PayLink.PaymentProcessing`) MUST have these 4 folders:
*   **`Domain/`** — Pure C# business logic and entities (e.g., `Wallet.cs`, `Payment.cs`). Zero dependencies on HTTP or EF Core.
*   **`Application/`** — The orchestration layer. Contains **Commands**, **Queries**, and their **Handlers** (using MediatR). This layer orchestrates the Domain and calls the Ports.
*   **`Infrastructure/`** — The Adapters and Database layer.
    *   `Infrastructure/Adapters/`: External API implementations (e.g., `ElectroCoAdapter`, `SmsAdapter`).
    *   `Infrastructure/Persistence/`: EF Core entity configurations (`IEntityTypeConfiguration`) AND Repositories (to encapsulate complex database reads and writes).
*   **`Endpoints/`** — Contains the Minimal API routes or Controllers.

## 3. CQRS & MediatR (Commands & Queries)
We use **Light CQRS** powered by MediatR.
*   **Controllers** are extremely thin. They do not call Services directly. They construct a `Command` or `Query` object and send it via `_mediator.Send()`.
*   **Commands (Writes):** Handlers load Domain entities, apply business rules, and save via `IApplicationDbContext`.
*   **Queries (Reads):** Handlers bypass the Domain entities entirely. They use `AsNoTracking()` and project directly into DTOs for maximum performance.

## 4. Configuration & The Options Pattern
**STRICT RULE:** Never hardcode values (like timeouts, limits, fees, batch sizes, or retry counts) inside the C# code.
*   All configurable values must be placed in `appsettings.json`
*   Access them using the **Options Pattern** (`IOptions<MySettings>`) injected into your classes.
*   *Example:* Instead of `Task.Delay(5000)`, use `Task.Delay(_settings.PollingIntervalMs)`.

## 5. Communication & Transactions
*   **Synchronous (Interfaces):** If a module needs an immediate result (e.g., holding funds), it uses an interface from `Contracts` (e.g., `IWalletService`). This uses the shared `IApplicationDbContext` and is part of the same ACID transaction.
*   **Asynchronous (Events):** If a module just wants to announce something (e.g., "Payment Completed"), it publishes an event. It does NOT wait for other modules to finish.
*   **Unit of Work:** The `PayLinkDbContext` is the Unit of Work. Only the top-level Handler calls `SaveChangesAsync()`. If an error is thrown midway, nothing is saved.

## 6. The Outbox Pattern (Reliable Events)
We never send events directly to MediatR and hope for the best. 
1. We save an `OutboxMessage` to the database in the **exact same transaction** as our business data.
2. The Host's `OutboxBackgroundService` polls this table every few seconds, publishes the events via MediatR, and marks them as processed.
3. If an event fails 3 times, it is marked as a Dead Letter (DLQ) for investigation.

## 7. Idempotency & Error Handling
*   **Idempotency:** Any Command that changes money/state must implement `IIdempotentCommand`. The Host's global pipeline handles the deduplication automatically.
*   **Exceptions:** Business rule violations throw a `DomainException` (400), `NotFoundException` (404), or `ConflictException` (409). The Global Exception Handler formats the HTTP response.