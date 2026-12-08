# 1. Architecture Style: Layered Monolith vs. Hexagonal Modular Monolith

## Status
Accepted

## Context
The brief requires us to design a "layered or hexagonal modular monolith." We need an architecture that guarantees financial correctness (ACID transactions) while remaining maintainable by a team of developers and easy to extend with new billers (Hard Case #8). 

We had to choose between two monolith styles.

## Options Considered

### Option A: Traditional Layered Monolith
A standard N-Tier architecture with projects divided by technical concern (e.g., `PayLink.Controllers`, `PayLink.Services`, `PayLink.Repositories`, `PayLink.Data`).
*   **Pros:** Very fast to set up. Developers are familiar with it. No complex project references.
*   **Cons:** Promotes tight coupling. A `PaymentService` can easily query the `Wallet` database tables directly. Over time, the business logic bleeds across domains, leading to a "big ball of mud." Testing business logic requires mocking the entire application.

### Option B: Hexagonal Modular Monolith (Clean Architecture)
The system is divided by **business capability** (Modules) rather than technical layers. Each module is a separate `.csproj` with internal Hexagonal layers (`Domain`, `Application`, `Infrastructure`, `Endpoints`). 
*   **Pros:** Strict boundaries. Modules cannot reference each other's code directly; they must use interfaces in `PayLink.Contracts`. The Domain layer is pure C# with zero external dependencies, making unit testing extremely fast. Adding a new biller (Hard Case #8) only touches one module.
*   **Cons:** High initial setup complexity (Dependency Injection wiring, shared interfaces, multiple `.csproj` files). Slower to navigate for a beginner.

## Decision
We chose **Option B: Hexagonal Modular Monolith**. 

Because PayLink handles money, we cannot afford a "big ball of mud." The upfront cost of setting up separate projects and Contracts is heavily outweighed by the compiler-enforced boundaries. This architecture also perfectly positions us to evolve Notifications and Reconciliation into an event-driven style in Phase 2, as required by the brief.

## Consequences
*   **Positive:** Testability is maximized. The core Wallet and Payment logic can be tested without a database. Modules are strictly decoupled.
*   **Negative:** More boilerplate. Developers must understand the difference between `Domain`, `Application`, and `Infrastructure`.
*   **Mitigation:** We created `mental-model.md`, `guardrails.md`, and `reference-commands.md` to guide the team and enforce the boundaries.