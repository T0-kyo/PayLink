namespace PayLink.AccountsWallet.Application.DTOs;

/// <summary>FR-3: available and held balance, both computed from the ledger.</summary>
public sealed record WalletBalanceDto(decimal Available, decimal Held, string Currency);
