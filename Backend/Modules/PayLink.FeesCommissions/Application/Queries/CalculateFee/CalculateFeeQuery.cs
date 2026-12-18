using MediatR;
using PayLink.FeesCommissions.Application.DTOs;

namespace PayLink.FeesCommissions.Application.Queries.CalculateFee;

/// <summary>FR-8: preview service fee and total amount before submitting a payment.</summary>
public sealed record CalculateFeeQuery(
    string? BillerCode,
    Guid? BillerId,
    Guid? ServiceId,
    decimal Amount) : IRequest<FeeQuoteDto>;
