using MediatR;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.Shared.Exceptions;

namespace PayLink.PaymentProcessing.Application;

/// <summary>FR-8: live bill inquiry combined with PayLink service fee preview.</summary>
public sealed record InquireBillQuery(
    string BillerCode,
    string CustomerReference,
    Guid AccountId) : IRequest<BillInquiryResult>;

public sealed record BillInquiryResult(
    string BillerCode,
    string CustomerReference,
    decimal Amount,
    decimal Fee,
    decimal Total);

public sealed class InquireBillHandler(
    IBillerGateway biller,
    IFeeCalculator fees) : IRequestHandler<InquireBillQuery, BillInquiryResult>
{
    public async Task<BillInquiryResult> Handle(InquireBillQuery request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.BillerCode))
            throw new DomainException("BillerCode is required.");
        if (string.IsNullOrWhiteSpace(request.CustomerReference))
            throw new DomainException("CustomerReference is required.");

        var normalizedBiller = request.BillerCode.Trim().ToUpperInvariant();
        var customerRef = request.CustomerReference.Trim();

        var billAmount = await biller.InquireAsync(normalizedBiller, customerRef, ct);
        var fee = await fees.CalculateFeeAsync(normalizedBiller, billAmount.Amount, request.AccountId, ct);

        return new BillInquiryResult(normalizedBiller, customerRef, billAmount.Amount, fee, billAmount.Amount + fee);
    }
}
