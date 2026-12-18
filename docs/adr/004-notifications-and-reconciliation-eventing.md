# 4. Evolving Notifications and Reconciliation to an Event-Driven Style

## Status
Accepted

## Context
The brief (section 4) asks us to evolve at least **Notifications** and **Reconciliation** into an
event-driven or service-based style, with an ADR that explains the choice and the alternatives.

Both modules sit on the edge of the money flow:

* **Notifications** must react to payment outcomes (receipt on success, reason on failure, "still
  processing" on `Unknown`) and must never delay, fail or roll back a payment. Hard case 5 makes this
  concrete: the SMS provider is down while a payment completes.
* **Reconciliation** must compare a biller's daily settlement file with our own records, resolve
  payments left in `Unknown`, and produce a difference report for support. It runs once a day, over
  data produced by another module, and it is the only thing allowed to move a payment out of `Unknown`
  after the retry schedule is exhausted.

Neither module owns the `PAYMENTS` table, and both are useless if the payment module has to wait for
them.

## Options Considered

### Option A: Synchronous calls from the payment flow
`PaymentOrchestrator` calls `INotificationService.SendAsync()` and the nightly job calls payment code
directly.
*   **Pros:** Simplest to write. Immediate feedback.
*   **Cons:** A dead SMS provider fails a completed payment (hard case 5 fails). A slow provider adds
    its latency to every payment. Reconciliation would need a reference to another module's internals,
    breaking the guardrails.

### Option B: In-process MediatR events published directly by the payment module
Publish `PaymentCompletedEvent` to MediatR right after `SaveChangesAsync`.
*   **Pros:** Decoupled handlers, no extra infrastructure.
*   **Cons:** **Lost events.** If the process dies between the commit and the publish, the receipt is
    gone forever and nothing retries it. We already rejected this shape in ADR-003 for the same reason.

### Option C: Transactional Outbox + MediatR handlers (chosen)
1. The payment module saves the payment **and** an `OutboxMessage` for `PaymentCompletedEvent`,
   `PaymentFailedEvent` or `PaymentUnknownEvent` in the same transaction (ADR-003).
2. `OutboxBackgroundService` publishes each message to MediatR, at-least-once, with retry and a dead
   letter queue.
3. `PayLink.Notifications` subscribes with `INotificationHandler<T>` (the Observer pattern) and only
   writes `Pending` rows - it never sends anything inside the event handler.
4. `NotificationDeliveryWorker` picks due rows, sends through `ISmsSender` / `IEmailSender` /
   `IPushSender`, and retries up to 3 times before marking the row `Undelivered` (FR-23).
5. `PayLink.Reconciliation` is a separate module with its own tables. It reads payments through
   `IPaymentReconciliationReader` and finalizes them through `IPaymentCallbackService`, so the payment
   module keeps ownership of its table and its state machine.

*   **Pros:** No lost events; payment latency does not include provider latency; a dead provider is a
    notification row, not a failed payment; both modules can later be extracted into their own services
    by swapping the transport (the outbox publisher) for a broker, without touching payment code.
*   **Cons:** Slight delivery delay (one outbox poll). More moving parts: an outbox row, a worker, and a
    notification table to monitor. Notifications are at-least-once, so the handler must be idempotent -
    we enforce that with a unique index on `(PaymentId, Trigger, Channel)`.

### Option D: RabbitMQ from day 1
Modules talk over a broker.
*   **Pros:** Ready for physical service extraction; industry standard.
*   **Cons:** Operational overhead for a single-process modular monolith, and eventual consistency in
    the money flow. Kept as the Phase-3 step described in ADR-003: the outbox publisher is the only
    piece that has to change.

## Decision
We chose **Option C**. The transactional outbox already existed for the payment module, so Notifications
becomes its first real subscriber and Reconciliation its first batch consumer. Both stay inside the
modular monolith for now, but neither is wired into the payment code path synchronously: the payment
flow only ever writes an outbox row.

Reconciliation's nightly run is scheduled by its own `BackgroundService` and is idempotent per
`(BillerCode, BusinessDate)`, so a restart cannot double-post a settlement file. A run that fails -
because the file could not be fetched, could not be parsed, or had no data rows at all - updates the
existing failed row for that biller and day rather than inserting a second one, so the unique index
keeps holding across retries. Payments in `Unknown`
are finalized only through `IPaymentCallbackService`, which keeps the payment state machine as the single
authority on transitions.

## Consequences
*   **Positive:** Hard case 5 passes by construction (the payment completes even when every provider is
    down). Notification retry counts are persisted, so a restart continues where it stopped. Support gets
    a difference report per biller per day, and a flagged payment is never changed silently.
*   **Negative:** Two more tables to watch (`Notifications`, `settlement_files`/`reconciliation_items`),
    and a second background worker competing for the same database.
*   **Mitigation:** All polling intervals, batch sizes, retry counts and the reconciliation run hour are
    configuration (`Notifications`, `Reconciliation` sections), and every background loop has a top-level
    `try-catch` so a database outage cannot crash the host (guardrail 7).
*   **Future:** Publishing outbox messages to RabbitMQ replaces `OutboxBackgroundService`'s transport only;
    the handlers, the ports and the payment code stay as they are.
