# Design Patterns Catalogue

The assignment requires the implementation and critique of at least 5 different design patterns. Below is the mapping of the patterns we used, followed by the deep-dive critiques required by the brief.

## Pattern Mapping Table

| # | Design Pattern | Module / Location | Core Problem Solved |
| :--- | :--- | :--- | :--- |
| 1 | **State** | `Modules/PayLink.PaymentProcessing/Domain/States/` | Enforces the strict payment lifecycle and prevents invalid transitions. |
| 2 | **Chain of Responsibility** | `Modules/PayLink.PaymentProcessing/Domain/Fraud/` | Executes fraud checks sequentially (Blocked -> Velocity -> Limit) with short-circuiting. |
| 3 | **Adapter & Factory** | `Modules/PayLink.BillerIntegration/Infrastructure/Adapters/` | Hides different external protocols and dynamically instantiates the correct integration. |
| 4 | **Observer** | `Backend/PayLink.Host/BackgroundServices/OutboxBackgroundService.cs` | Decouples modules by broadcasting domain events to multiple subscribers via MediatR. |
| 5 | **Command & Mediator** | `Modules/*/Application/Commands/` | Encapsulates write requests as objects (Command) and routes them to their specific Handler (Mediator). |
| *6* | *Strategy* | *`Modules/PayLink.FeesCommissions/Application/Services/FeeCalculator.cs`* | *Calculates dynamic service fees (Fixed, Percentage, Tiered) based on biller rules.* |
| *7* | *Repository* | *`Modules/*/Infrastructure/Persistence/`* | *Abstracts EF Core database queries behind an interface.* |
| *8* | *Unit of Work* | *`Backend/PayLink.Host/Presistence/PayLinkDbContext.cs`* | *Ensures atomic transactions across multiple tables/modules.* |
| *9* | *Options* | *`PayLink.Host/Configurations/` and each module's `Configurations/`* | *Binds `appsettings.json` to strongly-typed settings objects.* |
| *10* | *Pipeline Behavior (Decorator)* | *`Backend/PayLink.Host/Behaviors/IdempotencyBehavior.cs`* | *Wraps MediatR requests to handle cross-cutting concerns (Idempotency).* |

*(Note: Patterns 1-5 are documented in detail below as required by the rubric. Patterns 6-10 are listed as additional architectural strengths).*

---

## 1. State Pattern
**Location:** Payment Processing Module
**Problem:** The payment lifecycle has strict transitions (e.g., `SentToBiller` -> `Completed` or `Unknown`). Without the pattern, developers write massive `switch` statements that are easy to bypass, leading to invalid state changes.
**Code Before:** *(To be filled at the end)*
**AI Refactoring Prompt & Answer:** *(To be filled at the end)*
**Critique of AI Answer:** *(To be filled at the end)*
**Final Code:** *(Link to `PaymentStates.cs`)*

---

## 2. Chain of Responsibility
**Location:** Payment Processing Module (Fraud Checks)
**Problem:** Before holding funds, we must check if the account is blocked, then check velocity limits, then check daily limits. If we hardcode this, we cannot easily reorder or add new checks.
**Code Before:** *(To be filled at the end)*
**AI Refactoring Prompt & Answer:** *(To be filled at the end)*
**Critique of AI Answer:** *(To be filled at the end)*
**Final Code:** *(Link to `FraudCheckHandlerBase.cs`)*

---

## 3. Adapter & Factory Patterns
**Location:** Biller Integration Module
**Problem:** PayLink integrates with multiple billers using different protocols (REST, SOAP, Async). The Payment module should not know about these protocols, nor should it know how to instantiate them.
**Code Before:** *(To be filled at the end)*
**AI Refactoring Prompt & Answer:** *(To be filled at the end)*
**Critique of AI Answer:** *(To be filled at the end)*
**Final Code:** *(Link to `IBillerGateway.cs` and the Factory)*

---

## 4. Observer Pattern
**Location:** Host / Outbox Background Service
**Problem:** When a payment completes, multiple things must happen (Send SMS, Audit Log, Update Wallet). If the Payment module calls these directly, it becomes tightly coupled and slow.
**Code Before:** *(To be filled at the end)*
**AI Refactoring Prompt & Answer:** *(To be filled at the end)*
**Critique of AI Answer:** *(To be filled at the end)*
**Final Code:** *(Link to MediatR `_mediator.Publish()` and `INotificationHandler`)*

---

## 5. Command & Mediator Patterns
**Location:** Application Layer (CQRS)
**Problem:** Passing raw HTTP request data directly into business logic makes it hard to route requests, validate them, and apply cross-cutting concerns (like Idempotency) without modifying the Controllers. 
**Code Before:** *(To be filled at the end)*
**AI Refactoring Prompt & Answer:** *(To be filled at the end)*
**Critique of AI Answer:** *(To be filled at the end)*
**Final Code:** *(Link to `ProcessPaymentCommand.cs` and its Handler)*