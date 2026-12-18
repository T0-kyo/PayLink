using MediatR;
using PayLink.Contracts.Idempotency;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Application.Commands.HoldFunds;

/// <summary>
/// Internal (not exposed over HTTP). Standalone entry point for "hold funds" when there is no
/// bigger orchestrator transaction. Payment Processing calls <c>IWalletService.HoldAsync</c> directly
/// instead, so the hold shares ITS unit of work.
/// </summary>
public sealed record HoldFundsCommand(Guid WalletId, Money Amount, string Reference) : IRequest, IIdempotentCommand
{
    public string IdempotencyKey => $"wallet:hold:{WalletId}:{Reference}";
}
