namespace PayLink.FeesCommissions.Application.DTOs;

public sealed record CommissionDto(
    Guid Id,
    Guid AgentId,
    Guid PaymentId,
    decimal ServiceFee,
    decimal CommissionAmount,
    DateTime CreatedAt);
