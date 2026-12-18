namespace PayLink.AccountsWallet.Domain.Enums;

/// <summary>FR-4: a wallet is topped up by a (simulated) card or by cash handed to an agent.</summary>
public enum TopUpMethod
{
    Card = 0,
    AgentCash = 1
}
