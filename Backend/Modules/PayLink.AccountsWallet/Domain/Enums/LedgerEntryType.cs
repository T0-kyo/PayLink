namespace PayLink.AccountsWallet.Domain.Enums;

/// <summary>
/// Effect of each entry type on the two balances (balances are ALWAYS derived from the ledger):
/// <list type="bullet">
/// <item><b>Credit</b>      available +amount (top-up, refund of a completed payment, ...)</item>
/// <item><b>Commission</b>  available +amount (agent commission)</item>
/// <item><b>Hold</b>        available −amount, held +amount (funds reserved for a payment)</item>
/// <item><b>Release</b>     available +amount, held −amount (payment failed → money back)</item>
/// <item><b>Debit</b>       held −amount (payment confirmed → hold becomes a final charge)</item>
/// </list>
/// </summary>
public enum LedgerEntryType
{
    Credit = 0,
    Debit = 1,
    Hold = 2,
    Release = 3,
    Commission = 4
}
