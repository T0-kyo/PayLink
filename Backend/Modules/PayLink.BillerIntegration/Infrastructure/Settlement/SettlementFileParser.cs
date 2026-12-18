using System.Globalization;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.Contracts.Billers;

namespace PayLink.BillerIntegration.Infrastructure.Settlement;

/// <summary>
/// Turns a biller settlement file into normalized lines.
/// Every biller writes its file differently, so each shape gets its own small parser here.
/// Adding a biller with a new settlement format touches this file only (NFR-4).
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

        foreach (var parts in ReadRows(content))
        {
            if (parts.Length < 4)
                continue;

            lines.Add(new BillerSettlementLine(
                Reference: parts[0],
                Amount: ParseAmount(parts[2]),
                IsPaid: parts[3].Equals("Paid", StringComparison.OrdinalIgnoreCase)));
        }

        return lines;
    }

    // NetCo: Reference,Status,Message (no amount column)
    private static IReadOnlyList<BillerSettlementLine> ParseNetCo(string content)
    {
        var lines = new List<BillerSettlementLine>();

        foreach (var parts in ReadRows(content))
        {
            if (parts.Length < 2)
                continue;

            lines.Add(new BillerSettlementLine(
                Reference: parts[0],
                Amount: null,
                IsPaid: parts[1].Equals("Success", StringComparison.OrdinalIgnoreCase)
                        || parts[1].Equals("Paid", StringComparison.OrdinalIgnoreCase)));
        }

        return lines;
    }

    /// <summary>Skips the header row, ignores blank lines, trims every cell.</summary>
    private static IEnumerable<string[]> ReadRows(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            yield break;

        var rows = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (var row in rows.Skip(1))
        {
            var trimmed = row.Trim();

            if (trimmed.Length == 0)
                continue;

            var parts = trimmed.Split(',');

            for (var i = 0; i < parts.Length; i++)
                parts[i] = parts[i].Trim();

            if (parts[0].Length == 0)
                continue;

            yield return parts;
        }
    }

    private static decimal? ParseAmount(string raw) =>
        decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
            ? amount
            : null;
}
