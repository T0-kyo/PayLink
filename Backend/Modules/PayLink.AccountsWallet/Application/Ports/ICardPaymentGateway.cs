using PayLink.Shared.ValueObjects;

namespace PayLink.AccountsWallet.Application.Ports;

public sealed record CardChargeResult(bool Succeeded, string? FailureReason);

/// <summary>Port for charging a card to fund a top-up. Adapter: <c>SimulatedCardPaymentAdapter</c>.</summary>
public interface ICardPaymentGateway
{
    /// <param name="cardToken">A tokenised card – raw card numbers are never accepted or stored.</param>
    Task<CardChargeResult> ChargeAsync(string cardToken, Money amount, string reference, CancellationToken ct);
}
