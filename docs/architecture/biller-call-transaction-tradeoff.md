# Biller-Call Transaction Trade-Off

## Current Design

In `PaymentOrchestrator.ProcessAsync`, the payment flow executes inside a single scoped `PayLinkDbContext` unit of work:

1. Validate catalog rules (`IBillerCatalogService.EnsurePaymentAllowedAsync`) and fraud checks.
2. Compute the service fee (`IFeeCalculator.CalculateFeeAsync`).
3. Hold `payment.Amount + payment.Fee` in the wallet (`IWalletService.HoldFundsAsync`, tracked in EF Core — not yet saved).
4. Call the external biller over HTTP (`IBillerGateway.PayAsync`, 10-second timeout).
5. Transition the payment (`Completed`, `Failed` → `Refunded`, or `Unknown`), capture or release the hold, append audit records, and enqueue outbox events.
6. Persist everything in a single `repo.SaveAsync(...)` (`SaveChangesAsync`).

## Trade-Offs

- **Pros (why we kept this design for Phase 2):**
  - Simple atomic commit: payment status, wallet ledger entries, audit entries, and outbox events succeed or roll back together in one database transaction.
  - Zero risk of orphaned `FundsHeld` rows when the process crashes *before* calling the biller.
- **Cons (known risks):**
  - The EF Core change tracker (and, if a transaction were explicitly opened, a DB connection) stays open across the outbound HTTP call (up to 10 seconds on timeout).
  - If the biller succeeds *and* the PayLink process crashes between step 4 and step 6 (before `SaveChangesAsync`), PayLink has no persisted `SentToBiller` row to retry or match automatically — nightly reconciliation must flag the payment as a discrepancy.
  - Concurrent payment requests against the same wallet rely on database concurrency control / unique constraints at commit time rather than an already-committed hold row.

## Mitigation Already in Place

- Every live biller adapter (`ElectroCoAdapter`, `AquaCoAdapter`, `TopUpNetAdapter`, `NetCoAdapter`) maps timeouts within the 10-second window to `BillerPaymentOutcome.Unknown` and retains the wallet hold until resolved by callback, retry, or reconciliation.
- **Idempotency safety:** `IdempotencyBehavior` deletes the request-owned `Started` record only on `BaseException` (business/domain failures before commit). Unexpected exceptions (timeouts, cancellations, crashes) keep the `Started` record so blind retries receive `409 Conflict` instead of risking a double charge, and abandoned records expire via `DatabaseCleanupService`'s retention TTL. Reusing a key with a modified payload returns `409 Conflict` (`PayloadMismatchException`).
- Nightly reconciliation compares biller settlement files against `IPaymentReconciliationReader` and flags discrepancies.

## Future Improvement (Out of Scope for Current Submission)

Split `ProcessAsync` into two committed phases:
1. Commit `Payment` in `FundsHeld`/`SentToBiller` with the wallet hold and an outbox command.
2. Perform the outbound biller HTTP call outside any open DB unit of work, then commit the terminal transition (`Completed`, `Failed`/`Refunded`, or `Unknown`) in a second short transaction.