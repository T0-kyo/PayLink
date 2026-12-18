using MediatR;
using PayLink.Shared.ValueObjects;

namespace PayLink.PaymentProcessing.Application;

public record BillInquiryResult(Money BillAmount, Money Fee, Money Total);

public record InquireBillQuery(
    Guid AccountId,
    string BillerCode,
    string CustomerReference)
    : IRequest<BillInquiryResult>;
