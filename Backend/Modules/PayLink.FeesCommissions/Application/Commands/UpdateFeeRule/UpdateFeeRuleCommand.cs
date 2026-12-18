using MediatR;
using PayLink.FeesCommissions.Application.DTOs;

namespace PayLink.FeesCommissions.Application.Commands.UpdateFeeRule;

/// <summary>FR-24: edit fee values (or activate/deactivate the rule) without redeploying.</summary>
public sealed record UpdateFeeRuleCommand(
    Guid FeeRuleId, FeeRuleInputDto Rule, bool IsActive, string? BillerCode = null) : IRequest;
