# 3. Module Communication & Event Delivery: MediatR + Transactional Outbox

## Status
Accepted

## Context
A single action (like paying a bill) requires the `PaymentProcessing`, `Wallet`, and `Notifications` modules to work together. 

We need to decide how these modules communicate. Specifically, we must handle two distinct flows:
1.  **The Money Flow:** Holding funds and recording the payment must be immediate and atomic (no double-charging).
2.  **The Side-Effects:** Sending an SMS receipt must not block the payment process if the SMS provider is slow or down (Hard Case #5).

## Options Considered

### Option A: Fully Synchronous (Direct Interface Calls)
Every module calls the next module directly (e.g., `Payment` calls `Wallet`, then `Payment` calls `Notifications`).
*   **Pros:** Simple to understand. Guaranteed execution order.
*   **Cons:** Extremely fragile. If the SMS provider times out, the HTTP request hangs. If the SMS throws an error, the entire database transaction rolls back, meaning the customer doesn't pay the bill just because the SMS failed. 

### Option B: Custom In-Memory Event Bus (Fire-and-Forget)
Modules publish C# events to a custom `IEventPublisher` that immediately triggers the subscriber in the background.
*   **Pros:** Decouples the modules. Doesn't block the HTTP request.
*   **Cons:** **Risk of data loss.** If the server crashes 1 millisecond after the payment is saved but *before* the event is published, the SMS is lost forever. There is no persistence or retry mechanism.

### Option C: Full Message Broker (RabbitMQ) from Day 1
Modules communicate exclusively via a RabbitMQ container.
*   **Pros:** Industry standard for high-throughput. Fully asynchronous and resilient.
*   **Cons:** Massive operational overhead for Phase 1. Introduces eventual consistency to the money flow. Overkill for a single-process Modular Monolith.

### Option D: Hybrid Sync + MediatR & Transactional Outbox (Chosen)
We use **Synchronous Interfaces** for critical money logic, and **MediatR + Outbox Pattern** for asynchronous side-effects.
1.  `Payment` calls `IWalletService.HoldFunds()` synchronously (ACID).
2.  `Payment` saves the Payment AND an `OutboxMessage` (representing `PaymentCompletedEvent`) in the *same database transaction*.
3.  A Host Background Worker reads the `OutboxMessage` and publishes it to internal handlers using MediatR.

*   **Pros:** 
    *   Achieves ACID guarantees for money. 
    *   Achieves 100% event delivery for side-effects (if the server crashes, the Outbox message survives).
    *   Uses MediatR for clean, decoupled in-memory routing of events to internal modules.

## Decision
We chose **Option D: MediatR + Transactional Outbox**. 

It perfectly balances the need for immediate financial consistency with the need for resilient, asynchronous side-effects. It completely eliminates the "lost event" problem of a custom event bus, without the complexity of deploying RabbitMQ in Phase 1.

## Consequences
*   **Positive:** The system will never lose an event. A biller timeout or an SMS failure will never block or crash the payment flow.
*   **Negative:** Events are processed with a slight delay (dependent on the Outbox polling interval). Requires maintaining a Background Worker and monitoring the Dead Letter Queue (DLQ) for failed events.
*   **Phase 2 Note:** As required by the brief, we will evolve the Outbox Background Worker in Phase 2 to publish messages to a **RabbitMQ** container. This will allow us to physically extract the `Notifications` and `Reconciliation` modules into separate services without changing the core Payment or Wallet logic.