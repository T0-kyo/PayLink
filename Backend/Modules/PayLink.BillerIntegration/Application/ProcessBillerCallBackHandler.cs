using MediatR;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Payments;

namespace PayLink.BillerIntegration.Application;

public class ProcessBillerCallbackHandler : IRequestHandler<ProcessBillerCallbackCommand, bool>
{
    private readonly IPaymentCallbackService _paymentCallbackService;

    public ProcessBillerCallbackHandler(IPaymentCallbackService paymentCallbackService)
    {
        _paymentCallbackService = paymentCallbackService;
    }

    public async Task<bool> Handle(ProcessBillerCallbackCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.EventId))
            throw new BillerValidationException("EventId cannot be empty.");

        if (string.IsNullOrWhiteSpace(request.PaymentReference))
            throw new BillerValidationException("PaymentReference cannot be empty.");

        if (!Guid.TryParse(request.PaymentReference, out var paymentId))
            throw new BillerValidationException("PaymentReference is not a valid payment id.");

        if (string.IsNullOrWhiteSpace(request.Status))
            throw new BillerValidationException("Callback status cannot be empty.");

        var normalizedStatus = request.Status.Trim();

        BillerPaymentOutcome outcome;
        if (normalizedStatus.Equals("Success", StringComparison.OrdinalIgnoreCase))
        {
            outcome = BillerPaymentOutcome.Completed;
        }
        else if (normalizedStatus.Equals("Failed", StringComparison.OrdinalIgnoreCase))
        {
            outcome = BillerPaymentOutcome.Failed;
        }
        else
        {
            throw new BillerValidationException($"Unsupported callback status '{request.Status}'.");
        }

        var failureReason = outcome == BillerPaymentOutcome.Failed
            ? (string.IsNullOrWhiteSpace(request.FailureReason) ? "Biller reported failure." : request.FailureReason)
            : null;

        await _paymentCallbackService.HandleBillerCallbackAsync(
            paymentId,
            outcome,
            request.ExternalReference,
            failureReason,
            cancellationToken);

        return true;
    }
}