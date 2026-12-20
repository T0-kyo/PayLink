# Design Patterns Catalogue

> **Known open issue (under team review):** This document is based on commit `3bd6555` with historical commit citations and includes an open conflict on idempotency behavior (`Started` record cleanup on exception and 409 vs 422 payload mismatch). Do not change idempotency code solely based on this document; verify against `IdempotencyBehavior.cs` and its tests first. The `TEAM INPUT NEEDED` boxes are documentation-evidence gaps only and do not require code changes to satisfy. Paths were corrected where verified (`Persistence`).

The assignment (brief section 4, Phase 2, item 3) asks for five patterns, each with the problem, the code before, the AI refactoring prompt and answer, our critique of that answer, and the final code, plus a table mapping each pattern to the folders in the repository.

Two rules were applied to the evidence in this document, because a critique that invents its own history is worthless to a TA who can read the commits:

* A **Code before** block appears only where git actually contains the earlier version. The commit that replaced it is named.
* An **AI refactoring prompt and answer** block appears only where `docs/prompt-log.md` records the exchange, with its date, author and tool. Where the log has no entry for a pattern, the section says so in a marked box rather than reconstructing a prompt nobody can verify. Two of the five sections need that box filled before submission. A third needs a decision recorded, not a prompt.
* The **Critique** blocks are our own reading of the final code, written against `3bd6555`. They describe what is in the repository today, not a claim about what the AI said at the time.

---

## Pattern Mapping Table

Paths are relative to the repository root (`Backend/` prefix omitted for brevity where the module name is given).

| # | Design Pattern | Module / Location | Core Problem Solved |
| :--- | :--- | :--- | :--- |
| 1 | **State** | `Modules/PayLink.PaymentProcessing/Domain/States/` | Enforces the strict payment lifecycle and prevents invalid transitions. |
| 2 | **Chain of Responsibility** | `Modules/PayLink.PaymentProcessing/Domain/Fraud/` | Executes fraud checks sequentially (Blocked -> Velocity -> Limit) with short-circuiting. |
| 3 | **Adapter & Factory** | `Modules/PayLink.BillerIntegration/Infrastructure/Adapters/` | Hides different external protocols and dynamically instantiates the correct integration. |
| 4 | **Observer** | `Backend/PayLink.Host/BackgroundServices/OutboxBackgroundService.cs` | Decouples modules by broadcasting domain events to multiple subscribers via MediatR. |
| 5 | **Command & Mediator** | `Modules/*/Application/Commands/` | Encapsulates write requests as objects (Command) and routes them to their specific Handler (Mediator). |
| *6* | *Strategy* | *`Modules/PayLink.FeesCommissions/Application/Services/FeeCalculator.cs`* | *Calculates dynamic service fees (Fixed, Percentage, Tiered) based on biller rules.* |
| *7* | *Repository* | *`Modules/*/Infrastructure/Persistence/`* | *Abstracts EF Core database queries behind an interface.* |
| *8* | *Unit of Work* | *`Backend/PayLink.Host/Persistence/PayLinkDbContext.cs`* | *Ensures atomic transactions across multiple tables/modules.* |
| *9* | *Options* | *`PayLink.Host/Configurations/` and each module's `Configurations/`* | *Binds `appsettings.json` to strongly-typed settings objects.* |
| *10* | *Pipeline Behavior (Decorator)* | *`Backend/PayLink.Host/Behaviors/IdempotencyBehavior.cs`* | *Wraps MediatR requests to handle cross-cutting concerns (Idempotency).* |

*(Note: Patterns 1-5 are documented in detail below as required by the rubric. Patterns 6-10 are listed as additional architectural strengths).*

---

## 1. State Pattern

**Location:** `Backend/Modules/PayLink.PaymentProcessing/Domain/States/` (`IPaymentState.cs`, `PaymentStates.cs`), consumed by `Domain/Payment.cs`.

### The problem

A payment moves through eight statuses: `Initiated`, `FundsHeld`, `Rejected`, `SentToBiller`, `Completed`, `Failed`, `Unknown`, `Refunded`. Not every move is legal. A payment can only be refunded after it completed or failed, never while it is `Unknown`, and it can only be sent to a biller after the funds were held. Money is involved, so an illegal transition is not a cosmetic bug: it produces a payment row that the wallet, the ledger and the biller disagree about.

### Code before, commit `ae8544f^` (3 December 2026)

Before `ae8544f`, `Payment` held the status in a settable property and each `Mark...` method guarded it with a private `EnsureState` helper. This is the whole guard mechanism as it existed in `Payment.cs` at that commit (the path then was `services/paylink-core/PayLink.Api/Modules/PaymentProcessing/Domain/Payment.cs`; the module moved to `Backend/Modules/PayLink.PaymentProcessing/` in `bcde674`):

```csharp
public PaymentStatus Status { get; private set; }

public void MarkFundsHeld()
{
    EnsureState(PaymentStatus.Initiated);
    Status = PaymentStatus.FundsHeld;
}

public void MarkCompleted()
{
    if (Status is not (PaymentStatus.SentToBiller or PaymentStatus.Unknown))
        throw new InvalidOperationException($"Cannot transition from {Status} to Completed.");
    Status = PaymentStatus.Completed;
}

public void MarkRefunded()
{
    EnsureState(PaymentStatus.Failed);
    Status = PaymentStatus.Refunded;
}

private void EnsureState(PaymentStatus expected)
{
    if (Status != expected)
        throw new InvalidOperationException($"Invalid transition from {Status}; expected {expected}.");
}
```

The rule for each transition lives inside the method that performs it, so the legal-transition table exists only as the sum of seven guards, and the guards are not even written in one style: `MarkCompleted` and `MarkFailed` accept two source statuses each while the other five accept one. The table cannot be read in one place, and it cannot be tested as a table.

The commit that replaced this is `ae8544f`, "refactor(payment-processing): replace enum checks with formal State Pattern", by Youssef Hassib. It came after the test-first pair `48b0b86` ("add failing state machine tests (TDD red)") and `773c736` ("implement payment state machine (TDD green)"), so the tests existed before the pattern did.

### AI refactoring prompt and answer

> **TEAM INPUT NEEDED.** `docs/prompt-log.md` has no entry for the State pattern. The prompt log jumps from requirements and design work to `2026-12-03` architecture and then `2026-12-08` implementation; the state machine commits `48b0b86` / `773c736` / `ae8544f` are not covered.
>
> Add the entry you actually used for this refactor, in the existing log format: date, author, stage, tool and model, the prompt text, a summary of the answer, and the verdict. Paste the prompt as you typed it, including the follow-ups, rather than a cleaned-up version. If the refactor was written without an AI prompt, write that down as the verdict instead; a "hand-written, AI used only for review" entry is honest and still counts.

### Critique of the refactored version

1. **The first transition table was wrong about refunds.** In `ae8544f`, `CompletedState` declared only `Status`, and `RefundedState` was reachable only from `FailedState`. But `RequestRefundHandler` accepts a refund only for a `Completed` payment (`Application/RequestRefund.cs`, the `payment.Status != PaymentStatus.Completed` guard) and `ReviewRefund` then calls `payment.MarkRefunded()` on it. With the `ae8544f` table that call threw. The mistake was not introduced by the pattern: the `EnsureState(PaymentStatus.Failed)` guard in the code before `ae8544f` had the same error. The pattern carried it forward and made it visible in one file, which is the most useful thing it did here. The fix arrived six days later in `db34c55` ("refactor(payment): add EF Core persistence, refund workflow..."), which added `MarkRefunded` to `CompletedState` and `FailedState`. The lesson is that a state table is only as good as the business rules fed into it: the pattern makes the table reviewable, but somebody still has to review it against the requirements, and we did not on the first pass.
2. **The pattern did not remove the switch it was meant to remove.** `Payment.ResolveState` (`Domain/Payment.cs:121`) still maps `PaymentStatus` to a state object, because EF Core persists the status as a scalar column and the state object has to be rebuilt on load. That is a fair compromise, but it leaves a runtime failure path: adding a value to the `PaymentStatus` enum without a matching case in `ResolveState` throws on the next load of an existing row, not at compile time. The compiler protects transitions inside the domain, not the persistence boundary.
3. **Illegal transitions surface as HTTP 500.** `PaymentStateBase.Invalid` (`Domain/States/IPaymentState.cs:27`) throws `InvalidOperationException`. The global handler (`PayLink.Host/Middleware/GlobalExceptionHandling.cs:24-31`) maps only `BaseException` to a chosen status code and everything else to `Internal Server Error`. So a request that hits an illegal transition looks like a server fault in the logs and to the client, when it is really a client or ordering error. `DomainException` (400) or `ConflictException` (409) would describe it accurately. This is a design choice we would revisit, not a defect we are hiding.
4. **We did not apply the pattern a second time, on purpose.** `Notifications/Domain/Notification.cs` has a three-state lifecycle and guards it with `EnsurePending` (`Notification.cs:95`), which is the `ae8544f^` style. For three states and one legal transition that is the right amount of machinery. If a third lifecycle appears, that decision should be revisited rather than copied.

### Final code

`Domain/States/IPaymentState.cs:3-28` (abridged):

```csharp
public interface IPaymentState
{
    PaymentStatus Status { get; }
    IPaymentState MarkFundsHeld();
    IPaymentState MarkRejected(string reason);
    IPaymentState MarkSentToBiller();
    IPaymentState MarkCompleted();
    IPaymentState MarkFailed(string reason);
    IPaymentState MarkUnknown();
    IPaymentState MarkRefunded();
}

public abstract class PaymentStateBase : IPaymentState
{
    public abstract PaymentStatus Status { get; }

    public virtual IPaymentState MarkFundsHeld() => Invalid(nameof(MarkFundsHeld));
    public virtual IPaymentState MarkRejected(string reason) => Invalid(nameof(MarkRejected));
    // ... one virtual per action, all routed to Invalid ...

    private IPaymentState Invalid(string action) =>
        throw new InvalidOperationException($"Cannot execute '{action}' while payment is in '{Status}' state.");
}
```

`Domain/States/PaymentStates.cs:3-51` (abridged; the full file is 51 lines and contains all eight states):

```csharp
public sealed class InitiatedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Initiated;
    public override IPaymentState MarkFundsHeld() => new FundsHeldState();
    public override IPaymentState MarkRejected(string reason) => new RejectedState();
}

public sealed class SentToBillerState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.SentToBiller;
    public override IPaymentState MarkCompleted() => new CompletedState();
    public override IPaymentState MarkFailed(string reason) => new FailedState();
    public override IPaymentState MarkUnknown() => new UnknownState();
}

public sealed class UnknownState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Unknown;
    public override IPaymentState MarkCompleted() => new CompletedState();
    public override IPaymentState MarkFailed(string reason) => new FailedState();
    // MarkRefunded() intentionally omitted -> throws InvalidOperationException
}

public sealed class CompletedState : PaymentStateBase
{
    public override PaymentStatus Status => PaymentStatus.Completed;
    public override IPaymentState MarkRefunded() => new RefundedState();
}
```

`Domain/Payment.cs:69-119`: every public `Mark...` method delegates to the current state and stores the state it returns, and `TransitionTo` is the only writer of `Status`:

```csharp
public void MarkFundsHeld() => TransitionTo(CurrentState.MarkFundsHeld());

private void TransitionTo(IPaymentState nextState)
{
    _state = nextState;
    Status = nextState.Status;
    MarkAsUpdated();
}
```

**Tests:** `Backend/Tests/PayLink.UnitTests/PaymentProcessing/PaymentStateMachineTests.cs` covers the initial state, the legal transitions per state, and the happy path to `Completed`. The tests were written before the pattern (`48b0b86`) and were kept green through the refactor.

---

## 2. Chain of Responsibility

**Location:** `Backend/Modules/PayLink.PaymentProcessing/Domain/Fraud/` (`IFraudCheckHandler.cs`, `AccountBlockedHandler.cs`, `VelocityHandler.cs`, `DailyLimitHandler.cs`, `FraudModels.cs`), composed in `PaymentProcessingModule.cs:31-43`, invoked from `Application/PaymentOrchestrator.cs:29`.

### The problem

Three gates must run before any money is held, in a fixed order: is the account blocked, has this account made too many payments in the last minute, would this payment exceed the customer's daily limit. The order matters for cost and for the message the customer sees: a blocked account should be told it is blocked, not that it hit a velocity limit. The set of gates is also expected to grow, which is why the thresholds live in `FraudSettings` (`MaxPaymentsPerMinute`, `BasicDailyLimit`, `VerifiedDailyLimit`) and are read through `IOptions` rather than hardcoded.

### Code before

There is no committed "before" for this pattern. The three handlers were added as new files in `61ba299` ("feat(payment-processing): implement fraud chain of responsibility (TDD green)"), immediately after the failing tests in `2849f60` ("test(payment-processing): add failing fraud chain tests (TDD red)"), and no earlier commit contains an inline version of these checks. The pre-pattern shape existed only in the design, so we do not present a reconstructed one here.

What the tests in `2849f60` establish is the behaviour the chain has to have: each handler can reject on its own, and the first rejection stops the rest.

### AI refactoring prompt and answer

Recorded in `docs/prompt-log.md`, Phase 2, dated `2026-12-03`, author Youssef Hassib, tool Gemini, stage "Architecture / Implementation".

Prompt as logged:

> "i was thinking maybe implementing the pipe and filter instead of chain of responsibility, what do you think?" followed by "so compare between chain of responsibility and pipe and filter"

Summary of the answer as logged: the AI evaluated Pipe and Filter as an alternative for the fraud checks and gave a side-by-side comparison across classification (architectural versus GoF behavioural), control flow (sequential transformation versus short-circuiting validation), coupling and boilerplate.

Verdict as logged: **Accepted**, with the reason "Retained **Chain of Responsibility** because `FraudChecks` (`AccountBlocked` → `Velocity` → `DailyLimit`) is a short-circuiting validation gate rather than a cumulative data-transformation pipeline, and keeping it preserves our GoF Design Pattern count."

### Critique of the answer

1. **The technical half of the answer is right.** A pipe-and-filter pipeline transforms a record as it passes through and every filter normally runs; a chain of responsibility stops at the first handler that answers. Fraud checks are gates, not transformations: once the account is blocked there is nothing useful to compute downstream, and running the remaining checks would cost two extra queries to produce a rejection reason the customer should not see. The AI's distinction between "cumulative transformation" and "short-circuiting validation" is the correct axis for this decision.
2. **The second half of the logged reason is not a design reason.** "Keeping it preserves our GoF Design Pattern count" is a rubric argument, and we recorded it as part of the verdict, so it should be read as one. If the chain were the wrong fit, the pattern count would not have saved it. The design reason in the first half is the one that decides the question, and it is the reason we kept.
3. **The AI did not raise the coupling that the comparison hides.** Both options were presented as drop-in, but the three handlers are pure predicates over `FraudCheckContext` (`Domain/Fraud/FraudModels.cs`), and the data that fills that context is fetched in `ProcessPaymentHandler.cs:32-50` with two EF Core queries: a count over the last minute and a sum over the Cairo business day. So the daily-limit rule is split across two files: the arithmetic and the message live in `DailyLimitHandler`, the window and the exclusion of rejected, failed and refunded payments live in the handler that builds the context. Changing the limit window means editing the handler, not the rule. The chain would be more useful if each check owned its own data access through a port.
4. **The chain is wired by hand, and the wiring is easy to break.** `PaymentProcessingModule.cs:35-42` builds `blocked.SetNext(velocity).SetNext(dailyLimit)` and returns the head. `SetNext` returns the argument rather than the receiver (`IFraudCheckHandler.cs:13-17`), so the expression is correct only because the head is captured in a variable first. A builder that takes a list would make the order explicit and testable; the current form is verified by `FraudChainTests` but is fragile to edit.

### Final code

`Domain/Fraud/IFraudCheckHandler.cs:11-26`:

```csharp
public abstract class FraudCheckHandlerBase : IFraudCheckHandler
{
    private IFraudCheckHandler? _next;

    public IFraudCheckHandler SetNext(IFraudCheckHandler next)
    {
        _next = next;
        return next;
    }

    public FraudCheckResult Handle(FraudCheckContext context)
    {
        var result = Check(context);
        if (!result.IsAllowed)
            return result;

        return _next?.Handle(context) ?? FraudCheckResult.Allow();
    }

    protected abstract FraudCheckResult Check(FraudCheckContext context);
}
```

`PaymentProcessingModule.cs:31-43`:

```csharp
services.AddScoped<IFraudCheckHandler>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<FraudSettings>>().Value;

    var blocked = new AccountBlockedHandler();
    var velocity = new VelocityHandler(maxPaymentsPerMinute: settings.MaxPaymentsPerMinute);
    var dailyLimit = new DailyLimitHandler(
        basicLimit: settings.BasicDailyLimit,
        verifiedLimit: settings.VerifiedDailyLimit);

    blocked.SetNext(velocity).SetNext(dailyLimit);
    return blocked;
});
```

`Domain/Fraud/DailyLimitHandler.cs`:

```csharp
public class DailyLimitHandler(decimal basicLimit, decimal verifiedLimit) : FraudCheckHandlerBase
{
    protected override FraudCheckResult Check(FraudCheckContext context)
    {
        var limit = context.IsVerified ? verifiedLimit : basicLimit;
        return context.SpentToday + context.PaymentAmount > limit
            ? FraudCheckResult.Reject($"Daily limit of {limit} EGP exceeded.")
            : FraudCheckResult.Allow();
    }
}
```

**Tests:** `Backend/Tests/PayLink.UnitTests/PaymentProcessing/FraudChainTests.cs`.

---

## 3. Adapter and Factory

**Location:** `Backend/Modules/PayLink.BillerIntegration/Infrastructure/Adapters/` (`IBillerAdapter.cs`, `IInquiryAdapter.cs`, `ISettlementAdapter.cs`, `ElectroCoAdapter.cs`, `AquaCoAdapter.cs`, `NetCoAdapter.cs`, `TopUpNetAdapter.cs`), `Infrastructure/BillerAdapterFactory.cs`, `Application/BillerGateway.cs`.

### The problem

PayLink talks to four external billers and they do not look alike. ElectroCo is a signed REST API that implements payment, inquiry and settlement, and its v2 contract counts money in piasters. AquaCo implements payment and live inquiry. NetCo implements payment and a settlement file, with no inquiry. TopUpNet implements payment only and answers later on a callback endpoint. The payment module must not know any of this, and the ElectroCo v2 change (section 2.4 of the brief) proved the point: it had to be absorbed without touching the domain modules.

### Code before, commit `878c650` (3 December 2026)

Before the Biller Integration module existed, the payment module shipped one class that answered for every biller. From `Modules/PaymentProcessing/Adapters/InMemoryAdapters.cs` at `878c650`:

```csharp
public class StubBillerGateway : IBillerGateway
{
    public Task<decimal> InquireAsync(string billerCode, string customerReference, CancellationToken ct = default) =>
        Task.FromResult(100.00m);

    public Task<BillerPaymentResult> PayAsync(Guid paymentId, string billerCode, string customerReference, decimal amount, CancellationToken ct = default) =>
        Task.FromResult(new BillerPaymentResult(BillerPaymentOutcome.Completed, ExternalReference: $"EXT-{paymentId:N}"));
}
```

The `billerCode` parameter is accepted and ignored. One implementation stands in for four protocols, which is fine for a stub and is exactly the shape that stops being fine as soon as the first real protocol arrives.

The factory arrived in `21eb1e9` ("chore: add adapter skeletons and factory structure to compile tests", 12 December) with the selection logic still empty:

```csharp
public class BillerAdapterFactory
{
    private readonly IEnumerable<IBillerAdapter> _adapters;

    public IBillerAdapter GetAdapter(string billerCode)
    {
        return null!;
    }
}
```

Four follow-up commits then filled it in: `7da979e` (selection logic and `BillerNotSupportedException`), `dbf6cc8` (case-insensitive match), `5ac3ea6` (trim whitespace), `807cb04` (throw on null input). Each of those is a gap the first factory version had: it returned `null!`, so an unmatched biller code would have surfaced as a `NullReferenceException` at the call site instead of a domain error, and the match was case-sensitive and untrimmed until those commits.

### AI refactoring prompt and answer

> **TEAM INPUT NEEDED.** `docs/prompt-log.md` has no entry for the adapter or factory work, although the commits `a0ec672` through `469bd8e` (12-13 December) are on main. Add the prompt used for the ElectroCo adapter, in the existing log format. If the adapters were written by hand from the mock biller's contract, record that as the verdict; the TDD sequence (`a0ec672` failing tests, then `032d381` implementation) is itself good evidence and can be cited in the entry.

### Critique

1. **The first interface was too wide, and two adapters had to lie to satisfy it.** In the original `IBillerAdapter`, `InquireAsync` was part of the payment interface, so `TopUpNetAdapter` and `NetCoAdapter`, which have no inquiry capability, had to implement it. Both returned a hardcoded `Task.FromResult(0m)`, so a caller that asked them for a bill amount would have been told the bill was zero. Commit `f453564` ("refactor: segregate adapter interfaces and update factory routing", 13 December) removed `InquireAsync` from `IBillerAdapter` and introduced `IInquiryAdapter`, so an adapter now declares only the capabilities it has and the factory throws `BillerNotSupportedException` for the rest. That is the interface-segregation correction to the first design, and it is visible in the diff of that commit.
2. **The factory performs a linear scan on every call.** `GetPaymentAdapter`, `GetInquiryAdapter` and `GetSettlementAdapter` each run `FirstOrDefault` over an `IEnumerable` resolved from DI (`BillerAdapterFactory.cs:22-66`). With four billers this is irrelevant, and we are not changing it. It is worth naming because the fix is trivial (a dictionary built in the constructor) and the current form makes a duplicate `BillerCode` registration resolve silently to whichever adapter the container enumerates first.
3. **The v2 change is the real evidence that the boundary holds.** Commit `9ee47c7` ("breaking change: electro co V2") touched nine files: `ElectroCoAdapter.cs`, `BillerSettings.cs`, `appsettings.json`, the seeded `BillerConfiguration.cs`, two migrations plus the model snapshot, the adapter tests, and the mock. No file under `AccountsWallet`, `PaymentProcessing`, `FeesCommissions`, `Notifications` or `PayLink.Contracts` changed, which is what `docs/changes/electroco-v2.md` claims and what the commit shows. A piaster conversion and an HMAC signature header stayed inside one adapter class.
4. **The gateway is a thin pass-through, and that is correct.** `BillerGateway` (`Application/BillerGateway.cs`) resolves the adapter and forwards. It implements `IBillerGateway` and `ISettlementGateway` from `PayLink.Contracts`, so the payment module depends on the contract, not on the integration module. We would keep this split: the factory owns selection, the gateway owns the port, the adapter owns the protocol.

### Final code

`Infrastructure/Adapters/IBillerAdapter.cs`:

```csharp
public interface IBillerAdapter
{
    string BillerCode { get; }
    Task<BillerPaymentResult> PayAsync(Guid paymentId, string customerReference, Money amount, CancellationToken ct = default);
}
```

`Infrastructure/BillerAdapterFactory.cs:22-35` (one of three selection methods; the other two are identical in shape):

```csharp
public IBillerAdapter GetPaymentAdapter(string billerCode)
{
    if (string.IsNullOrWhiteSpace(billerCode))
        throw new BillerNotSupportedException(billerCode ?? "NULL");

    var trimmedCode = billerCode.Trim();
    var adapter = _paymentAdapters.FirstOrDefault(a =>
        a.BillerCode.Equals(trimmedCode, StringComparison.OrdinalIgnoreCase));

    if (adapter == null)
        throw new BillerNotSupportedException(billerCode);

    return adapter;
}
```

`Application/BillerGateway.cs:19-27`:

```csharp
public async Task<BillerPaymentResult> PayAsync(Guid paymentId, string billerCode, string customerReference, Money amount, CancellationToken ct = default)
{
    var adapter = _factory.GetPaymentAdapter(billerCode);
    return await adapter.PayAsync(paymentId, customerReference, amount, ct);
}
```

**Tests:** `Backend/Tests/PayLink.UnitTests/BillerIntegration/` contains `BillerFactoryTests`, `BillerGatewayTests` and one test class per adapter (`ElectroCoAdapterTests`, `AquaCoAdapterTests`, `NetCoAdapterTests`, `TopUpNetAdapterTests`). `ElectroCoAdapterTests` was updated in `9ee47c7` to assert the v2 payload, the piaster conversion and the signature on all three calls.

---

## 4. Observer

**Location:** publisher side `Backend/PayLink.Host/Persistence/OutboxWriter.cs` and `Backend/PayLink.Host/BackgroundServices/OutboxBackgroundService.cs`; subscribers `Modules/PayLink.FeesCommissions/Application/EventHandlers/PaymentCompletedEventHandler.cs` and `Modules/PayLink.Notifications/Application/Handlers/PaymentEventsNotificationHandler.cs`.

### The problem

When a payment completes, two modules have to react: Fees and Commissions records the agent's commission, and Notifications queues an SMS, email or push message. If Payment Processing calls each of them, it has to know both, it has to wait for the slower one, and an SMS provider outage becomes a payment failure. The customer's money has already moved by then, so a notification must not be able to undo it. Audit has to be written in the same unit of work as the payment, which is a different requirement, and we handled it differently (see critique 5).

### Code before, commit `878c650` (3 December 2026)

From `Modules/PaymentProcessing/Application/PaymentOrchestrator.cs` at `878c650`, inside `ProcessAsync`:

```csharp
switch (billerResult.Outcome)
{
    case BillerPaymentOutcome.Completed:
        payment.MarkCompleted();
        await wallet.CaptureHoldAsync(command.AccountId, payment.Id, totalAmount, ct);
        await events.PublishCompletedAsync(
            new PaymentCompletedEvent(
                payment.Id,
                command.AccountId,
                command.BillerCode,
                command.Amount,
                fee,
                DateTimeOffset.UtcNow),
            ct);
        break;
    // Failed and Unknown branches publish in the same way
}
```

The orchestrator awaited a single `IEventPublisher` port inside the payment flow, and its only implementation was `StubEventPublisher`, which did nothing. There was one publisher, no subscribers, and the notification work would have had to be added inside the payment transaction. That is the coupling the pattern removes.

### AI refactoring prompt and answer

Recorded in `docs/prompt-log.md`, Phase 2, dated `2026-12-08`, author Alhussain, tool DeepSeek, stage "Implementation". The entry is about the outbox publisher, which is the Observer's delivery mechanism.

Prompt as logged:

> "why are failed requests just marked as done? don't we have an error colum to save the error happened? and we can leave it unprocessed so we try in it later... and maybe have something like how many errors where generated and if it passes the limit like 3 we can move it to another table or something so we can investigate"

Summary of the answer as logged: the AI added `RetryCount` to the `OutboxMessage` entity and implemented the dead-letter behaviour, stopping retries after three failures while preserving the error.

Verdict as logged: **Fixed**, with the reason that the AI initially wrote a catch block that set `ProcessedOn = DateTime.UtcNow` on failure, which would have lost the event permanently, and the team forced retry counts and dead-letter logic instead.

A second entry from the same day is part of the same work: prompt "why are you using hardcoded numbers?? didn't we say to use the options pattern?", verdict **Rejected**, which produced `OutboxSettings` and `IdempotencySettings` instead of a hardcoded 5-second poll and batch size of 20.

### Critique

1. **The AI's first draft would have lost payment events, and the log records it.** Marking a failed message as processed is the worst possible outcome for this particular event, because a lost `PaymentCompletedEvent` means an agent never gets the commission recorded for a payment the customer has already paid. The team caught it, and the shipped code retries (`OutboxBackgroundService.cs:74-85`). The log entry is worth keeping in the report as an example of a plausible-looking answer that was wrong in the direction of silence.
2. **The shipped dead-letter is a status, not a queue.** On the third failure the service sets `ProcessedOn` (`OutboxBackgroundService.cs:77-82`) and logs a critical line. Nothing reads those rows afterwards: there is no admin endpoint, no replay command and no audit entry, so recovering a dead-lettered event today means editing the database. The retry limit is implemented; the "move it somewhere we can investigate" half of the request is not. We would state this plainly in the report rather than claim a full DLQ.
3. **Unknown types are dropped silently, which is the same failure mode one level down.** `Type.GetType(message.Type)` (`OutboxBackgroundService.cs:54`) resolves the assembly-qualified name stored in the row. If an event type is renamed or moved between assemblies, old rows stop resolving, and the code logs a warning and marks them processed (`OutboxBackgroundService.cs:55-59`). No retry, no dead letter. For a system whose outbox is the only path from a committed payment to a commission row, that is a real gap, and it is cheap to close by treating an unresolvable type like any other failure.
4. **Delivery is at-least-once, and every subscriber has to know it.** The batch is published message by message, each in its own DI scope, and the `OutboxMessage` rows are saved once after `Task.WhenAll` (`OutboxBackgroundService.cs:89-91`). If that final save fails, the batch runs again and the events publish a second time. The design answers this in the subscribers rather than in the dispatcher: `PaymentEventsNotificationHandler` checks for existing channels before inserting, and `RecordCommissionCommand` is idempotent on the payment id. That is a defensible choice, but it is a rule each new subscriber must follow, and nothing enforces it.
5. **Audit is still a direct call, not a subscriber.** The orchestrator calls `audit?.Record(...)` inline for every money movement (`PaymentOrchestrator.cs`, the `Record` helper). That keeps the audit row inside the same unit of work as the payment, which FR-25 wants, so the coupling is deliberate. The cost is that the Observer does not cover audit, and the original problem statement in the first draft of this document ("Send SMS, Audit Log, Update Wallet") overstated what the pattern does here.

### Final code

`PayLink.Host/Persistence/OutboxWriter.cs:18-37`:

```csharp
public void Enqueue(INotification integrationEvent)
{
    var eventType = integrationEvent.GetType();

    var message = new OutboxMessage
    {
        Id = Guid.CreateVersion7(),
        Type = eventType.AssemblyQualifiedName ?? eventType.FullName ?? eventType.Name,
        Content = JsonSerializer.Serialize(integrationEvent, eventType),
        OccurredOn = DateTime.UtcNow,
        RetryCount = 0
    };

    _db.Set<OutboxMessage>().Add(message);
}
```

`PayLink.Host/BackgroundServices/OutboxBackgroundService.cs:62-85` (the dispatch and failure path):

```csharp
if (integrationEvent != null)
{
    await innerMediator.Publish(integrationEvent, stoppingToken);
}

message.ProcessedOn = DateTime.UtcNow;
// ... catch:
message.RetryCount++;
message.Error = ex.Message;

if (message.RetryCount >= 3)
{
    _logger.LogCritical($"Message {message.Id} failed 3 times. Moving to Dead Letter status.");
    message.ProcessedOn = DateTime.UtcNow;
}
else
{
    message.ProcessedOn = null;
}
```

Subscribers, both registered by MediatR as `INotificationHandler<PaymentCompletedEvent>`: `PaymentCompletedEventHandler` (Fees and Commissions, agent commissions only) and `PaymentEventsNotificationHandler` (Notifications, one pending row per channel). Two modules react to one event, and neither is referenced by Payment Processing.

**Tests:** `Backend/Tests/PayLink.UnitTests/Notifications/NotificationPipelineTests.cs` and `FeesCommissions/CommissionTests.cs` (`PaymentCompletedEventHandlerTests`).

---

## 5. Command and Mediator

**Location:** commands and handlers under `Modules/*/Application/` (`ProcessPaymentCommand.cs`, `ProcessPaymentHandler.cs` in Payment Processing), endpoints in `Modules/PayLink.PaymentProcessing/Endpoints/PaymentEndpoints.cs`, cross-cutting behaviour in `Backend/PayLink.Host/Behaviors/IdempotencyBehavior.cs`.

> **OPEN REVIEW — idempotency behavior:** The critique below notes a conflict between code/tests and the architecture trade-off note (whether `Started` is deleted or retained on exception, and 409 vs 422 mismatch). That behavior is under team review; verify `IdempotencyBehavior.cs` and tests before making changes. This section documents the current implementation concerns, not a final resolution.

### The problem

An HTTP endpoint has to do four things that are not business logic: read the request, enforce the idempotency header, choose the right handler, and shape the response. If each endpoint does them by hand, every new route re-implements them and drifts. The payment endpoint also needed a single place where a duplicate submission could be stopped before the handler ran, which a pipeline behaviour gives and a controller action does not.

### Code before, commit `878c650` (3 December 2026)

From `Modules/PaymentProcessing/Endpoints/PaymentEndpoints.cs` at `878c650`:

```csharp
public record CreatePaymentRequest(
    Guid AccountId,
    string BillerCode,
    string CustomerReference,
    decimal Amount,
    bool IsAccountBlocked = false,
    bool IsVerified = true,
    int PaymentsInLastMinute = 1,
    decimal SpentToday = 0m);

app.MapPost("/api/payments", async (
    [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
    [FromBody] CreatePaymentRequest request,
    PaymentOrchestrator orchestrator,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(idempotencyKey))
        return Results.BadRequest(new { error = "Idempotency-Key header is required." });

    var command = new ProcessPaymentCommand(
        IdempotencyKey: idempotencyKey,
        AccountId: request.AccountId,
        BillerCode: request.BillerCode,
        CustomerReference: request.CustomerReference,
        Amount: request.Amount,
        FraudContext: new FraudCheckContext(
            request.IsAccountBlocked,
            request.IsVerified,
            request.PaymentsInLastMinute,
            request.SpentToday,
            request.Amount));

    var payment = await orchestrator.ProcessAsync(command, ct);
    // response shaped inline
});
```

Two problems are visible in that version, and they are the reason the endpoint was rewritten. The endpoint injects `PaymentOrchestrator` directly, so it knows the application service by name and every new route would too. And the fraud inputs come from the request body: a caller could post `IsAccountBlocked: false, SpentToday: 0` and pass its own fraud check. The final version derives all of that on the server.

### AI refactoring prompt and answer

Recorded in `docs/prompt-log.md`, Phase 2, dated `2026-12-08`, author Alhussain, tool DeepSeek. The entry covers the idempotency behaviour that wraps every command.

Prompt as logged:

> "this was an idempotency key I used to do... so why don't we have the body hash so we can also compare the body etc... also wouldn't querying the db for each post request gonna be slow even if I have an index on the key..."

Summary of the answer as logged: the AI admitted it had missed `BodyHash` and explained that a database-backed idempotency check is slower than Redis but is the correct trade-off for durability in a financial system.

Verdict as logged: **Fixed**, because the initial entity had no `BodyHash` and no `ResponseHeaders`, so a client could reuse a key with a different payload; the entity was changed to reject that.

> **TEAM INPUT NEEDED.** No prompt-log entry records the decision to route endpoints through MediatR rather than call the application service directly, or the move of the fraud context to the server side. The change appears in `db34c55` with `ProcessPaymentHandler.cs` and a rewritten `PaymentEndpoints.cs`. If that was an AI-assisted refactor, add the entry; if it was a review finding, record it as a team decision with the reason, which is what the report needs either way.

### Critique

1. **The mediator earns its place at the pipeline, not at the call site.** `mediator.Send(command)` is not obviously better than calling the handler: it trades a compile-time-checked method call for a runtime lookup. What justifies it here is `IdempotencyBehavior`, which sees every `IIdempotentCommand` before its handler runs, plus the fact that the same pipeline covers the wallet and biller-callback commands without those endpoints repeating the logic. The argument is measurable: seven commands implement `IIdempotentCommand` (`ProcessPaymentCommand`, `RecordCommissionCommand`, `HoldFundsCommand`, `ReleaseFundsCommand`, `DebitWalletCommand`, `TopUpWalletCommand`, `ProcessBillerCallBackCommand`), so the pipeline covers most of the commands that move money, not one showcase route.
2. **The behaviour is opt-in by interface, and the refund commands are outside it.** `IdempotencyBehavior.Handle` starts with `if (request is not IIdempotentCommand) return await next();` (`IdempotencyBehavior.cs:30-31`), so a command has duplicate protection only if it declares the marker. Seven commands do (`ProcessPaymentCommand`, `RecordCommissionCommand`, `HoldFundsCommand`, `ReleaseFundsCommand`, `DebitWalletCommand`, `TopUpWalletCommand`, `ProcessBillerCallBackCommand`). `RequestRefundCommand` and `ReviewRefundCommand` do not, and the only guard in `RequestRefundHandler` is an `alreadyExists` read followed by a separate insert, which is not enforced by the database. Mitigation: require the marker on any command that moves money, and enforce the refund duplicate check with a unique constraint rather than a prior read, so a repeated request cannot produce a second refund record.
3. **The catch-all in the behaviour conflicts with the architecture note, and the key release is not proof that nothing was committed.** `IdempotencyBehavior.cs:96-101` wraps `next()` in a bare `catch` that deletes the `Started` record and rethrows, for every exception: domain rejections, `OperationCanceledException`, and unexpected failures alike. The payment row and the wallet ledger are committed inside `next()` (one `SaveChanges` at the end of `PaymentOrchestrator.ProcessAsync`), and the idempotency record is marked `Completed` by a separate `SaveChanges` after it. An exception raised between those two commits therefore releases the key while the money has already moved, and the released key allows the request to run again. `IdempotencyBehaviorTests.Handle_UnexpectedException_RemovesOwnedStartedRecordAndAllowsRetry` asserts the current behaviour, while `docs/architecture/biller-call-transaction-tradeoff.md` states the opposite ("keeps the Started idempotency record intact on unexpected non-BaseException failures"). Code, test and architecture note currently describe different rules, and the note has to be corrected or the behaviour changed before the report claims that retries are safe. Mitigation, and the rule we would adopt: keep the `Started` record whenever the outcome of the attempt is uncertain, and allow the request to run again only after reconciliation confirms the earlier attempt had no effect. Exception type alone does not prove that nothing was committed, so a classification of exceptions can narrow what gets released, but it cannot be used as the evidence that justifies a release.
4. **Stale reclaim re-runs the handler instead of reconciling the earlier attempt.** When a `Started` record is older than `IdempotencySettings.StaleProcessingMinutes` (default 5), the behaviour resets `CreatedAt` and runs the handler again (`IdempotencyBehavior.cs:53-62`). The earlier attempt is not checked against the payment or ledger state first. Stale reclaim should not be treated as a safe recovery path after an uncertain outcome: the correct sequence is to reconcile the earlier attempt, confirm it had no effect, and only then let the handler run. For a demo the current behaviour is defensible, but the report must not describe the system as "one payment, one charge" without this caveat.
5. **The endpoint still owns two things the mediator does not.** `PaymentEndpoints.cs:54-84` parses and length-checks the `Idempotency-Key` header and scopes the key per account (`payment:{accountId:N}:{key}`) before sending the command. That is deliberate, since the scope is a routing decision, but it means the "thin endpoint" claim is partial: header validation and key scoping are still per-endpoint code, and the next endpoint that needs idempotency will copy them.
6. **The command still carries the client-supplied fraud flags, now unused.** `ProcessPaymentCommand` declares `bool IsAccountBlocked = false, bool IsVerified = true` (`ProcessPaymentCommand.cs:13-14`), left over from the version in which the endpoint trusted them. Nothing reads them any more: `ProcessPaymentHandler` builds `FraudCheckContext` from the account loaded on the server. They are dead parameters with permissive defaults, so the next caller that passes them will believe it is setting something. They should be deleted from the record rather than left in place as a trap.

### Final code

`Application/ProcessPaymentCommand.cs` (current intended shape; if flags still exist in code remove them):

```csharp
public record ProcessPaymentCommand(
    string IdempotencyKey,
    Guid AccountId,
    string BillerCode,
    string CustomerReference,
    Money Amount)
    : IRequest<ProcessPaymentResult>, IIdempotentCommand;
```

`Endpoints/PaymentEndpoints.cs:54-84` (abridged):

```csharp
app.MapPost("/api/payments", async (
    [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
    [FromBody] CreatePaymentRequest request,
    ICurrentUser currentUser,
    IMediator mediator,
    CancellationToken ct) =>
{
    var accountId = RequireAccountId(currentUser);

    if (string.IsNullOrWhiteSpace(idempotencyKey))
        throw new DomainException($"The '{IdempotencyHeader}' header is required.");

    // Decision #9: scope idempotency key per payer account.
    var scopedKey = $"payment:{accountId:N}:{idempotencyKey.Trim()}";

    var command = new ProcessPaymentCommand(
        IdempotencyKey: scopedKey,
        AccountId: accountId,
        BillerCode: request.BillerCode,
        CustomerReference: request.CustomerReference,
        Amount: request.Amount);

    var result = await mediator.Send(command, ct);

    return Results.Ok(result);
})
.RequireAuthorization(PayLinkPolicies.Authenticated);
```

`Application/ProcessPaymentHandler.cs:23-62`: the handler loads the account, asks the biller catalog whether the payment is allowed, counts the last minute's payments and sums today's amounts over the Cairo business day, builds `FraudCheckContext` from server-side data, and calls the orchestrator. Nothing in that path trusts the client for identity, role, verification or blocked status.

**Tests:** `ProcessPaymentHandlerTests.cs`, `IdempotencyBehaviorTests.cs` and `PaymentOrchestratorTests.cs` in `Backend/Tests/PayLink.UnitTests/PaymentProcessing/`.

---

## What these five patterns do not cover

Short list, so the report does not overclaim:

* `IdempotencyBehavior` cleanup/status-code behavior is under open team review (section 5, critique 3–4). Reconcile before allowing a retry, and correct the architecture note.
* The refund commands are outside the idempotency pipeline, and the refund duplicate check is a read rather than a database constraint (section 5, critique 2).
* Stale reclaim re-runs the handler without checking the earlier attempt (section 5, critique 4).
* `ProcessPaymentCommand` may still declare two unused client-supplied fraud flags; if present, remove them (section 5, critique 6).
* The outbox dead-letter is a status with no replay path, and unresolvable event types are dropped (section 4, critiques 2 and 3).
* Illegal payment transitions return HTTP 500 rather than a 4xx (section 1, critique 3).
* The fraud chain splits the daily-limit rule from the query that feeds it (section 2, critique 3).