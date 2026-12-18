using PayLink.Shared.Entities;
using PayLink.Shared.Exceptions;

namespace PayLink.Reconciliation.Domain;

/// <summary>One biller settlement file, for one business day. Owned by the Reconciliation module.</summary>
public class SettlementFile : BaseEntity
{
    public string BillerCode { get; private set; } = string.Empty;
    public DateOnly BusinessDate { get; private set; }
    public SettlementFileStatus Status { get; private set; }
    public int LineCount { get; private set; }
    public string? ErrorMessage { get; private set; }
    public DateTime ReceivedAt { get; private set; }

    private SettlementFile() { } // EF Core

    public SettlementFile(string billerCode, DateOnly businessDate, int lineCount, DateTime receivedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new DomainException("Biller code is required.");

        BillerCode = billerCode.Trim().ToUpperInvariant();
        BusinessDate = businessDate;
        LineCount = lineCount;
        Status = SettlementFileStatus.Reconciled;
        ReceivedAt = receivedAtUtc;
    }

    public static SettlementFile Failed(string billerCode, DateOnly businessDate, string error, DateTime receivedAtUtc) =>
        new(billerCode, businessDate, 0, receivedAtUtc)
        {
            Status = SettlementFileStatus.Failed,
            ErrorMessage = Trim(error)
        };

    /// <summary>Records another failed attempt on the row that already exists for this biller and day.</summary>
    public void MarkFailed(string error, DateTime receivedAtUtc)
    {
        Status = SettlementFileStatus.Failed;
        ErrorMessage = Trim(error);
        LineCount = 0;
        ReceivedAt = receivedAtUtc;
        MarkAsUpdated();
    }

    private static string Trim(string error) => error.Length <= 2000 ? error : error[..2000];

    public void SetLineCount(int lineCount)
    {
        LineCount = lineCount;
        MarkAsUpdated();
    }
}
