using MediatR;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Fees;
using PayLink.Shared.ValueObjects;

namespace PayLink.PaymentProcessing.Application;

public class InquireBillHandler(
    IBillerCatalogService billerCatalog,
    IBillerGateway billerGateway,
    IFeeCalculator feeCalculator)
    : IRequestHandler<InquireBillQuery, BillInquiryResult>
{
    public async Task<BillInquiryResult> Handle(InquireBillQuery request, CancellationToken ct)
    {
        await billerCatalog.EnsureInquiryAllowedAsync(
            request.BillerCode,
            request.CustomerReference,
            ct);

        var billAmount = await billerGateway.InquireAsync(
            request.BillerCode,
            request.CustomerReference,
            ct);

        var feeAmount = await feeCalculator.CalculateFeeAsync(
            request.BillerCode,
            billAmount.Amount,
            request.AccountId,
            ct);

        var fee = new Money(feeAmount);
        var total = billAmount + fee;

        return new BillInquiryResult(billAmount, fee, total);
    }
}
