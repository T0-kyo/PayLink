using System.Globalization;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.Contracts.Billers;

namespace PayLink.BillerIntegration.Infrastructure.Settlement;

/// <summary>
/// Turns a biller settlement file into normalized lines.
/// Every biller writes its file differently, so each shape gets its own small parser here.
/// Adding a biller with a new settlement format touches this file only (NFR-4).
///
/// A row that cannot be read is a hard error, never a silent skip: a dropped row makes the payment
/// look absent from the file, and an absent Unknown payment is failed and refunded. Rejecting the
/// file leaves every payment untouched for a human to look at.
/// </summary>
public class SettlementFileParser : ISettlementFileParser
{
    private const string ElectroCoBillerCode = "ELECTRO";
    private const string NetCoBillerCode = "NETCO";

    public bool CanParse(string billerCode) => Resolve(billerCode) is not null;

    public IReadOnlyList<BillerSettlementLine> Parse(string billerCode, string content)
    {
        var parser = Resolve(billerCode)
            ?? throw new BillerNotSupportedException(billerCode ?? "NULL");

        return parser(content);
    }

    private static Func<string, IReadOnlyList<BillerSettlementLine>>? Resolve(string? billerCode) =>
        billerCode?.Trim().ToUpperInvariant() switch
        {
            ElectroCoBillerCode => ParseElectroCo,
            NetCoBillerCode => ParseNetCo,
            _ => null
        };

    // ElectroCo: Reference,MeterNumber,Amount,Status
    private static IReadOnlyList<BillerSettlementLine> ParseElectroCo(string content)
    {
        var lines = new List<BillerSettlementLine>();

        foreach (var row in ReadRows(content))
        {
            var parts = row.Parts;

            if (parts.Length < 4)
                throw Malformed(ElectroCoBillerCode, row.LineNumber, $"expected 4 columns but found {parts.Length}");

            RequireReference(ElectroCoBillerCode, row.LineNumber, parts[0]);

            var amount = ParseAmount(parts[2])
                ?? throw Malformed(ElectroCoBillerCode, row.LineNumber, $"the amount '{Excerpt(parts[2])}' is not a number");

            lines.Add(new BillerSettlementLine(
                Reference: parts[0],
                Amount: amount,
                IsPaid: parts[3].Equals("Paid", StringComparison.OrdinalIgnoreCase)));
        }

        return lines;
    }

    // NetCo: Reference,Status,Message (no amount column)
    private static IReadOnlyList<BillerSettlementLine> ParseNetCo(string content)
    {
        var lines = new List<BillerSettlementLine>();

        foreach (var row in ReadRows(content))
        {
            var parts = row.Parts;

            if (parts.Length < 2)
                throw Malformed(NetCoBillerCode, row.LineNumber, $"expected at least 2 columns but found {parts.Length}");

            RequireReference(NetCoBillerCode, row.LineNumber, parts[0]);

            lines.Add(new BillerSettlementLine(
                Reference: parts[0],
                Amount: null,
                IsPaid: parts[1].Equals("Success", StringComparison.OrdinalIgnoreCase)
                        || parts[1].Equals("Paid", StringComparison.OrdinalIgnoreCase)));
        }

        return lines;
    }

    /// <summary>Skips the header row, ignores blank lines, trims every cell.</summary>
    private static IEnumerable<(int LineNumber, string[] Parts)> ReadRows(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            yield break;

        var rows = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        // Row 0 is the header, so data rows start at file line 2.
        for (var index = 1; index < rows.Length; index++)
        {
            var trimmed = rows[index].Trim();

            if (trimmed.Length == 0)
                continue;

            var parts = trimmed.Split(',');

            for (var i = 0; i < parts.Length; i++)
                parts[i] = parts[i].Trim();

            yield return (index + 1, parts);
        }
    }

    private static void RequireReference(string billerCode, int lineNumber, string reference)
    {
        if (reference.Length == 0)
            throw Malformed(billerCode, lineNumber, "the reference column is empty");
    }

    private static decimal? ParseAmount(string raw) =>
        decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
            ? amount
            : null;

    private static BillerSettlementFailedException Malformed(string billerCode, int lineNumber, string reason) =>
        new($"{billerCode} settlement file line {lineNumber} is malformed: {reason}. " +
            "The file was rejected so no payment is finalized against it.");

    private static string Excerpt(string value) =>
        value.Length <= 40 ? value : value[..40] + "...";
}
