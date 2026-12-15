using MediatR;

namespace PayLink.AccountsWallet.Application.Commands.UpgradeVerification;

/// <summary>FR-2: Basic → Verified (raises the daily limit applied by Fraud &amp; Limits).</summary>
public sealed record UpgradeVerificationCommand(Guid AccountId) : IRequest;
