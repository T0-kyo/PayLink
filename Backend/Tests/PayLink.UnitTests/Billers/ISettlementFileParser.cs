namespace PayLink.Contracts.Billers;

/// <summary>One normalized line of a biller settlement file.</summary>
/// <param name="Reference">The reference the biller echoes back (PayLink sends the payment id as the reference).</param>
/// <param name="Amount">Null when the biller's file does not carry an amount.</param>
/// <param name="IsPaid">True when the biller says it received the money.</param>
public record BillerSettlementLine(string Reference, decimal? Amount, bool IsPaid);

/// <summary>
/// Port implemented by Biller Integration: it knows each biller's file shape,
/// so a new biller with a new format never changes the Reconciliation module (NFR-4).
/// </summary>
public interface ISettlementFileParser
{
    bool CanParse(string billerCode);

    IReadOnlyList<BillerSettlementLine> Parse(string billerCode, string content);
}
