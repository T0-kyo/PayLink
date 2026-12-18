using MediatR;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.PaymentProcessing.Application;

/// <summary>FR-8: live bill inquiry combined with PayLink service fee preview.</summary>
public class InquireBillHandler(
    IBillerCatalogService billerCatalog,
    IBillerGateway billerGateway,
    IFeeCalculator feeCalculator)
    : IRequestHandler<InquireBillQuery, BillInquiryResult>
{
    public async Task<BillInquiryResult> Handle(InquireBillQuery request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.BillerCode))
            throw new DomainException("BillerCode is required.");
        if (string.IsNullOrWhiteSpace(request.CustomerReference))
            throw new DomainException("CustomerReference is required.");

        var normalizedBiller = request.BillerCode.Trim().ToUpperInvariant();
        var customerRef = request.CustomerReference.Trim();

        await billerCatalog.EnsureInquiryAllowedAsync(
            normalizedBiller,
            customerRef,
            ct);

        var billAmount = await billerGateway.InquireAsync(
            normalizedBiller,
            customerRef,
            ct);

        var feeAmount = await feeCalculator.CalculateFeeAsync(
            normalizedBiller,
            billAmount.Amount,
            request.AccountId,
            ct);

        var fee = new Money(feeAmount);
        var total = billAmount + fee;

        return new BillInquiryResult(billAmount, fee, total);
    }
}
