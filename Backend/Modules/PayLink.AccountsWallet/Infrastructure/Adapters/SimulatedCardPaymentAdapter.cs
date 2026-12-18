using Microsoft.Extensions.Options;
using PayLink.AccountsWallet.Application.Ports;
using PayLink.AccountsWallet.Application.Settings;
using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Infrastructure.Adapters;

/// <summary>
/// Simulated card processor (FR-4 "simulated card"). Approves everything except the one token
/// configured as "always declined", which lets tests and demos exercise the failure path.
/// </summary>
internal sealed class SimulatedCardPaymentAdapter(IOptions<AccountsWalletSettings> options) : ICardPaymentGateway
{
    public Task<CardChargeResult> ChargeAsync(string cardToken, Money amount, string reference, CancellationToken ct)
    {
        var declined = string.Equals(cardToken, options.Value.SimulatedDeclinedCardToken, StringComparison.Ordinal);

        return Task.FromResult(declined
            ? new CardChargeResult(false, "Card was declined by the issuer.")
            : new CardChargeResult(true, null));
    }
}
