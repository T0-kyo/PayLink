# Payment Module Refactoring Guide

Your initial implementation of the Payment Processing module is very strong. The State Pattern (`PaymentStates.cs`) and the Chain of Responsibility (`FraudCheckHandlerBase`) are implemented perfectly.

However, because you started before we finalized the Core Infrastructure, we need to align your module with the new `PayLink.Host` architecture, MediatR, and the shared Contracts. 

Please make the following changes. **Do not rewrite your business logic; just adapt the plumbing.**

---

### 1. Project Structure
*   **Delete the `Ports` folder:** All interfaces (`IWalletService`, `IBillerGateway`, `IFeeCalculator`) now live in `PayLink.Contracts`. The `IPaymentRepository` should move to `Infrastructure/Persistence`.
*   **Create an `Infrastructure` folder:**
    *   Move the `Adapters` folder inside `Infrastructure/Adapters`.
    *   Create `Infrastructure/Persistence`. Move `IPaymentRepository` and `InMemoryPaymentRepository` here (or delete them and use `IApplicationDbContext`).
*   **Delete `IEventPublisher`:** Delete `IEventPublisher.cs` and `StubEventPublisher`. We are using MediatR for events now.

### 2. Update `ProcessPaymentCommand`
Make it a proper MediatR `IRequest` and tell the Host it needs Idempotency protection.

```csharp
using MediatR;
using PayLink.Contracts.Idempotency;
using PayLink.PaymentProcessing.Domain.Fraud;
using PayLink.Shared.ValueObjects; // For Money

namespace PayLink.PaymentProcessing.Application;

// Change decimal to Money, implement IRequest<Payment>, and IIdempotentCommand
public record ProcessPaymentCommand(
    string IdempotencyKey,
    Guid AccountId,
    string BillerCode,
    string CustomerReference,
    Money Amount,
    FraudCheckContext FraudContext) 
    : IRequest<Payment>, IIdempotentCommand;
```

### 3. Update `Payment` Entity (Use `Money`)
Replace `decimal Amount` with `Money Amount` from `PayLink.Shared`.

```csharp
using PayLink.Shared.ValueObjects;

public class Payment
{
    private IPaymentState _state;
    public Guid Id { get; }
    public Guid AccountId { get; }
    public string BillerCode { get; }
    public Money Amount { get; } // <-- Changed from decimal to Money
    // ... rest of the file remains the same
}
```

### 4. Refactor the Orchestrator (Use MediatR & Remove Idempotency logic)
Because the Host now handles Idempotency globally via `IdempotencyBehavior`, you can **delete all idempotency checks** from `PaymentOrchestrator.cs`. Also, replace `IEventPublisher` with MediatR's `IPublisher`.

```csharp
using MediatR;
using PayLink.Contracts.Payments;
// ... other usings

namespace PayLink.PaymentProcessing.Application;

public class PaymentOrchestrator
{
    private readonly IPaymentRepository _repo;
    private readonly IFraudCheckHandler _fraudChain;
    private readonly IWalletService _wallet;
    private readonly IFeeCalculator _fees;
    private readonly IBillerGateway _biller;
    private readonly IPublisher _mediator; // <-- Changed to MediatR

    public PaymentOrchestrator(
        IPaymentRepository repo,
        IFraudCheckHandler fraudChain,
        IWalletService wallet,
        IFeeCalculator fees,
        IBillerGateway biller,
        IPublisher mediator) // <-- Injected MediatR
    {
        _repo = repo; _fraudChain = fraudChain; _wallet = wallet; 
        _fees = fees; _biller = biller; _mediator = mediator;
    }

    public async Task<Payment> ProcessAsync(ProcessPaymentCommand command, CancellationToken ct = default)
    {
        // 1. REMOVED the manual idempotency check (Handled by IdempotencyBehavior in Host)
        var payment = new Payment(command.AccountId, command.BillerCode, command.Amount);

        var fraudResult = _fraudChain.Handle(command.FraudContext);
        if (!fraudResult.IsAllowed)
        {
            payment.MarkRejected(fraudResult.Reason ?? "Fraud check failed.");
            await _repo.SaveAsync(payment, ct); 
            return payment;
        }

        var fee = await _fees.CalculateFeeAsync(command.BillerCode, command.Amount, command.AccountId, ct);
        var totalAmount = command.Amount + fee; // Money object handles math

        var held = await _wallet.HoldFundsAsync(command.AccountId, payment.Id, totalAmount, ct);
        if (!held)
        {
            payment.MarkRejected("Insufficient funds.");
            await _repo.SaveAsync(payment, ct);
            return payment;
        }

        payment.MarkFundsHeld();
        payment.MarkSentToBiller();

        var billerResult = await _biller.PayAsync(payment.Id, command.BillerCode, command.CustomerReference, command.Amount, ct);

        switch (billerResult.Outcome)
        {
            case BillerPaymentOutcome.Completed:
                payment.MarkCompleted();
                await _wallet.CaptureHoldAsync(command.AccountId, payment.Id, totalAmount, ct);
                
                // 2. USE MEDIATR TO PUBLISH EVENT
                await _mediator.Publish(new PaymentCompletedEvent(
                    payment.Id, command.AccountId, command.BillerCode, command.Amount, fee, DateTimeOffset.UtcNow), ct);
                break;

            case BillerPaymentOutcome.Failed:
                var reason = billerResult.FailureReason ?? "Biller declined.";
                payment.MarkFailed(reason);
                await _wallet.ReleaseHoldAsync(command.AccountId, payment.Id, totalAmount, ct);
                payment.MarkRefunded();
                
                // 3. USE MEDIATR TO PUBLISH EVENT
                await _mediator.Publish(new PaymentFailedEvent(
                    payment.Id, command.AccountId, command.BillerCode, command.Amount, reason, DateTimeOffset.UtcNow), ct);
                break;

            case BillerPaymentOutcome.Unknown:
                payment.MarkUnknown();
                break;
        }

        await _repo.SaveAsync(payment, ct);
        return payment;
    }
}
```

### 5. Create a MediatR Handler
Because we are using CQRS, the endpoint cannot call the Orchestrator directly anymore. You need to create a Handler class that wraps it.

```csharp
using MediatR;
using PayLink.PaymentProcessing.Domain;

namespace PayLink.PaymentProcessing.Application;

public class ProcessPaymentHandler : IRequestHandler<ProcessPaymentCommand, Payment>
{
    private readonly PaymentOrchestrator _orchestrator;

    public ProcessPaymentHandler(PaymentOrchestrator orchestrator) => _orchestrator = orchestrator;

    public async Task<Payment> Handle(ProcessPaymentCommand request, CancellationToken cancellationToken)
    {
        return await _orchestrator.ProcessAsync(request, cancellationToken);
    }
}
```

### 6. Update Endpoints (Use MediatR)
Remove the `PaymentOrchestrator` dependency. Inject `IMediator` instead.

```csharp
// In PaymentEndpoints.cs
group.MapPost("/api/payments", async (
    [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
    [FromBody] CreatePaymentRequest request,
    IMediator mediator, // <-- Inject MediatR
    CancellationToken ct) =>
{
    // ... building the command ...
    
    // Send via MediatR instead of calling the orchestrator
    var payment = await mediator.Send(command, ct); 
    
    // ... return result ...
});
```

### 7. Configuration (Options Pattern)
You hardcoded the limits in `PaymentProcessingModule.cs`:
`new VelocityHandler(maxPaymentsPerMinute: 5);`
`new DailyLimitHandler(basicLimit: 5000m, verifiedLimit: 30000m);`

Move these to `appsettings.json` and inject them using `IOptions<FraudSettings>` into the `PaymentProcessingModule` registration.

### 8. Wiring up in `PaymentProcessingModule.cs`
Register the MediatR handler and remove `IEventPublisher`.

```csharp
public static IServiceCollection AddPaymentProcessing(this IServiceCollection services)
{
    // 1. Register MediatR Handlers
    services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(PaymentProcessingModule).Assembly));

    // 2. Fraud Chain (Move limits to IOptions later)
    services.AddSingleton<IFraudCheckHandler>(_ => /* ... */);

    // 3. Register Orchestrator & Handler
    services.AddScoped<PaymentOrchestrator>();
    // ProcessPaymentHandler is automatically registered by MediatR, but you can add it explicitly if you prefer.

    // 4. Stubs (for now)
    services.AddSingleton<IPaymentRepository, InMemoryPaymentRepository>();
    services.AddScoped<IWalletService, StubWallet>();
    services.AddScoped<IFeeCalculator, StubFeeCalculator>();
    services.AddScoped<IBillerGateway, StubBillerGateway>();
    // REMOVED StubEventPublisher

    return services;
}
```
---

## 9. Missing Features (Must be implemented)

You have done a great job with the core flow, but these required features are currently missing from your assigned modules (Payment Processing & Fraud Checks):

### A. Refund Workflow (FR-27)
Currently, `RefundedState` only exists for `Failed -> Refunded` (releasing a hold). However, FR-27 requires a workflow for refunding a **Completed** payment. 
**Important Business Rule:** A customer cannot refund a completed payment just because they changed their mind. The money is already with the biller. This is an **Investigation & Approval** workflow.

1.  **Entity:** Create a `RefundRequest` entity in your Domain (`Id`, `PaymentId`, `RequestedBy`, `Reason` (Mandatory), `RefundAmount`, `Status` (Pending/Approved/Rejected), `ApprovedBy`, `DecidedAt`).
2.  **Customer Action:** Add an endpoint for customers to create a `RefundRequest` with a mandatory reason (e.g., "Paid wrong meter"). The Payment state remains `Completed` and no money moves yet.
3.  **Support Action:** Add an endpoint for Support to view pending requests and Approve or Reject them.
4.  **Approval Logic:** If approved, update the `RefundRequest` status to `Approved`. Then publish a `RefundApprovedEvent` via MediatR. *(The Wallet and Audit modules will listen to this event to handle the money and logging).*

### B. Real Fraud Data Queries (Security Fix)
Right now, `CreatePaymentRequest` asks the client to pass `PaymentsInLastMinute` and `SpentToday` in the HTTP body. **This is a massive security flaw** (a customer could just pass `SpentToday = 0` to bypass limits).
1.  Remove `PaymentsInLastMinute` and `SpentToday` from the API request DTO.
2.  The `FraudCheckContext` must be built inside the Handler or Orchestrator by querying the database (using `IApplicationDbContext` on the `PAYMENTS` table) to count the user's recent payments and sum their daily spend.

### C. Unknown Payment Resolution (Retries)
When a biller returns `Unknown` (timeout), the brief requires the system to re-query the biller at 1, 5, and 15 minutes.
1.  You need to implement a `BackgroundService` (or a Hangfire job) inside your module that looks for `Unknown` payments older than X minutes, calls `IBillerGateway.InquireAsync()`, and updates the payment state to `Completed` or `Failed` based on the response.

### D. Database Persistence
Delete `InMemoryPaymentRepository` and implement real EF Core persistence.
1.  Create `PaymentConfiguration.cs` and `RefundRequestConfiguration.cs` in `Infrastructure/Persistence/Configurations`.
2.  Map all properties. For `Amount` and `Fee`, ensure you configure the `.HasConversion()` for the `Money` Value Object to `decimal(14,2)`.
3.  Implement the `IPaymentRepository` using `IApplicationDbContext`.

### E. Options Pattern for Fraud Limits
The limits in `PaymentProcessingModule.cs` are hardcoded:
`new VelocityHandler(maxPaymentsPerMinute: 5);`
`new DailyLimitHandler(basicLimit: 5000m, verifiedLimit: 30000m);`
1.  Create a `FraudSettings` class (`MaxPaymentsPerMinute`, `BasicDailyLimit`, `VerifiedDailyLimit`).
2.  Add them to `appsettings.json`.
3.  Inject `IOptions<FraudSettings>` into the module registration and pass the values to the handlers.