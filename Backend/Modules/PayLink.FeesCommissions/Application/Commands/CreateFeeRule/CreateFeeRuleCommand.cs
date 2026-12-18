using MediatR;
using PayLink.FeesCommissions.Application.DTOs;

namespace PayLink.FeesCommissions.Application.Commands.CreateFeeRule;

/// <summary>Admin action. Returns the id of the new (active) rule.</summary>
public sealed record CreateFeeRuleCommand(
    Guid BillerId, Guid? ServiceId, FeeRuleInputDto Rule, string? BillerCode = null) : IRequest<Guid>;
