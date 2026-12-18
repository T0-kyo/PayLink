using MediatR;

namespace PayLink.Reconciliation.Application;

/// <summary>Manual trigger (support / demos). The nightly worker calls the service directly.</summary>
public sealed record RunReconciliationCommand(string BillerCode, DateOnly? BusinessDate, bool Force = false)
    : IRequest<ReconciliationRunResult>;

internal sealed class RunReconciliationCommandHandler(ReconciliationService service)
    : IRequestHandler<RunReconciliationCommand, ReconciliationRunResult>
{
    public Task<ReconciliationRunResult> Handle(RunReconciliationCommand request, CancellationToken ct)
    {
        var businessDate = request.BusinessDate ?? DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);

        return service.RunAsync(request.BillerCode, businessDate, request.Force, ct);
    }
}
