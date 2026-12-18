namespace PayLink.FeesCommissions.Application.DTOs;

/// <summary>FR-8: fee preview returned before paying.</summary>
public sealed record FeeQuoteDto(decimal BillAmount, decimal ServiceFee, decimal TotalAmount);
