# PayLink Developer Guardrails

**If your code violates these rules, your PR will be rejected.**

### 1. Module Boundaries (Strict Separation)
*   **NO Cross-Module References:** A Module cannot reference another Module's `.csproj`. If Payments needs Wallet data, it uses `IWalletService` from `PayLink.Contracts`.
*   **NO Shared Database Tables:** A module can only query tables it owns (see `modules.md`).
*   **Use `internal`:** Classes that are not meant to be shared outside the module (like internal adapters or helpers) must be marked `internal`.

### 2. Configuration (The Options Pattern)
*   **NO Hardcoded Values:** Never hardcode numbers like timeouts, retry limits, batch sizes, fees, or limits directly in the code.
*   **Use `IOptions<T>`:** Put all configurable values in `appsettings.json` and inject them using the Options Pattern (`IOptions<YourSettings>`).

### 3. Financial Precision
*   **Never use `double` or `float`.**
*   **Use the `Money` Value Object:** Always use the `Money` record from `PayLink.Shared` for amounts. It enforces 2 decimal places and prevents negative amounts. Do not pass raw `decimal` around the domain layer.

### 4. Database & Transactions (Unit of Work)
*   **Inject `IApplicationDbContext`:** Do not create your own `DbContext`. Inject the `IApplicationDbContext` interface from `PayLink.Contracts`.
*   **No Premature Saves:** Only the top-level Handler/Command owner (e.g., `PaymentOrchestrator`, `RequestRefundHandler`, `ReviewRefundHandler`, catalog commands) should call `SaveChangesAsync()`. Sub-services or domain entities should just modify the context. `IdempotencyBehavior` may save its own `IdempotencyRecords` records by design.
*   **Throw Exceptions to Rollback:** If a business rule fails midway, throw a `BaseException` (e.g., `DomainException`). Because `SaveChangesAsync()` won't be reached, the in-memory changes are automatically discarded (atomic rollback).

### 5. CQRS & MediatR
*   **Thin Controllers/Endpoints:** Endpoints must only map HTTP requests to `IRequest` objects and call `_mediator.Send()`.
*   **No Direct Service Calls:** Do not inject application services directly into endpoints. Use MediatR.
*   **Reads Bypass Domain:** Query handlers must use `.AsNoTracking()` and project directly into DTOs. Do not load Domain entities just to display them.
*   **Single MediatR scan per assembly:** Module projects must NOT call `AddMediatR` themselves. `Program.cs` registers each module assembly once. Duplicate assembly scans would register `INotificationHandler`s twice and make outbox events execute twice.

### 6. Events & Outbox
*   **Never publish cross-module events directly from modules:** Do not call `_mediator.Publish(...)` from handlers/domain code for cross-module side effects. Create an `INotification` event in `PayLink.Contracts` and enqueue it through `IOutboxWriter.Enqueue(evt)`.
*   **Outbox is Mandatory:** The outbox row must be added to the same scoped `IApplicationDbContext` before the top-level `SaveChangesAsync`, so the business data and the event commit in one transaction.
*   **Delivery:** Only `PayLink.Host`'s `OutboxBackgroundService` reads unprocessed `OutboxMessages`, resolves `Type` (assembly-qualified name), deserializes `Content`, and calls MediatR `IPublisher.Publish`. Failed messages retry up to the configured limit and are moved to dead-letter status at `RetryCount >= 3`.
*   **Subscriber idempotency:** Outbox delivery is at-least-once. Every `INotificationHandler` must be idempotent or guarded by a unique constraint (e.g., `Notifications` unique `(PaymentId, Trigger, Channel)`).
*   **Stable event type names:** Do not rename or move event classes after outbox rows may exist; `Type.GetType(message.Type)` resolves the stored assembly-qualified name.

### 7. Error Handling
*   **Throw Base Exceptions:** For expected business errors, use the existing exceptions from `PayLink.Shared.Exceptions` (like `DomainException` or `ConflictException`). You are also encouraged to create your own custom exceptions by inheriting from `BaseException` to define specific HTTP status codes.
*   **Global Handling:** Do not write `try-catch` blocks in your Controllers/Endpoints to handle business errors. Let the `GlobalExceptionHandler` format the HTTP response.
*   **Background Services:** Every `BackgroundService` must have a top-level `try-catch` inside its `while` loop to prevent the entire app from crashing if the database goes offline.

### 8. Testing & CI
*   **TDD Workflow:** Follow **Red** (failing test) → **Green** (minimal passing code) → **Refactor**. Commit the failing test *before* writing the implementation.
*   **Test Coverage:** Maintain >70% coverage on Domain and Application layers.
*   **Formatting:** Run `dotnet format Backend/Backend.slnx` before pushing, or the CI pipeline will fail.
*   **Hard Case Tests:** Every developer must write the integration tests for the specific Hard Cases (Section 2.7) assigned to their module.
*   **Pattern Documentation:** Every developer must keep notes on the Design Pattern their module uses (Problem, AI Prompt, Critique) for the final report.