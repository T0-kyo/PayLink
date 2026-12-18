using MediatR;
using PayLink.Contracts.Security;
using PayLink.FeesCommissions.Application.DTOs;
using PayLink.FeesCommissions.Application.Services;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.FeesCommissions.Application.Queries.CalculateFee;

internal sealed class CalculateFeeHandler(
    FeeCalculator feeCalculator,
    ICurrentUser currentUser,
    TimeProvider clock) : IRequestHandler<CalculateFeeQuery, FeeQuoteDto>
{
    public async Task<FeeQuoteDto> Handle(CalculateFeeQuery request, CancellationToken ct)
    {
        var billMoney = new Money(request.Amount);
        if (billMoney.Amount <= 0m)
            throw new DomainException("Bill amount must be greater than zero.");

        decimal feeAmount;
        if (!string.IsNullOrWhiteSpace(request.BillerCode))
        {
            var accountId = currentUser.AccountId ?? Guid.Empty;
            feeAmount = await feeCalculator.CalculateFeeAsync(request.BillerCode, billMoney.Amount, accountId, ct);
        }
        else if (request.BillerId is { } billerId && request.ServiceId is { } serviceId)
        {
            var fee = await feeCalculator.CalculateAsync(
                billerId, serviceId, billMoney, clock.GetUtcNow().UtcDateTime, ct);
            feeAmount = fee.Amount;
        }
        else
        {
            throw new DomainException("Either BillerCode or both BillerId and ServiceId must be provided.");
        }

        var feeMoney = new Money(feeAmount);
        return new FeeQuoteDto(billMoney.Amount, feeMoney.Amount, (billMoney + feeMoney).Amount);
    }
}
