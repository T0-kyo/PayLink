using Microsoft.EntityFrameworkCore;
using PayLink.Contracts.Data;
using PayLink.Contracts.Reconciliation;
using PayLink.PaymentProcessing.Domain;

namespace PayLink.PaymentProcessing.Infrastructure.Persistence;

/// <summary>
/// Read-only adapter for the Reconciliation module (see IPaymentReconciliationReader).
/// Reads only, never tracks, never saves - Reconciliation must not change a payment directly.
/// </summary>
public class EfPaymentReconciliationReader(IApplicationDbContext db) : IPaymentReconciliationReader
{
    public async Task<IReadOnlyList<PaymentRecord>> GetPaymentsInWindowAsync(
        string billerCode,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken ct = default)
    {
        var normalizedCode = (billerCode ?? string.Empty).Trim().ToUpperInvariant();

        var rows = await db.Set<Payment>()
            .AsNoTracking()
            .Where(p => p.BillerCode.ToUpper() == normalizedCode)
            .Where(p => p.CreatedAt >= fromUtc && p.CreatedAt < toUtc)
            .OrderBy(p => p.CreatedAt)
            .Select(p => new
            {
                p.Id,
                p.AccountId,
                p.BillerCode,
                Amount = p.Amount.Amount,
                Fee = p.Fee.Amount,
                Status = p.Status,
                p.BillerReference,
                p.CreatedAt
            })
            .ToListAsync(ct);

        return rows
            .Select(r => new PaymentRecord(
                r.Id,
                r.AccountId,
                r.BillerCode,
                r.Amount,
                r.Fee,
                MapStatus(r.Status),
                r.BillerReference,
                r.CreatedAt))
            .ToList();
    }

    public async Task<PaymentRecord?> GetByIdAsync(Guid paymentId, CancellationToken ct = default)
    {
        var row = await db.Set<Payment>()
            .AsNoTracking()
            .Where(p => p.Id == paymentId)
            .Select(p => new
            {
                p.Id,
                p.AccountId,
                p.BillerCode,
                Amount = p.Amount.Amount,
                Fee = p.Fee.Amount,
                Status = p.Status,
                p.BillerReference,
                p.CreatedAt
            })
            .FirstOrDefaultAsync(ct);

        if (row is null)
            return null;

        return new PaymentRecord(
            row.Id,
            row.AccountId,
            row.BillerCode,
            row.Amount,
            row.Fee,
            MapStatus(row.Status),
            row.BillerReference,
            row.CreatedAt);
    }

    /// <summary>
    /// payments.Status is stored as the enum name (see PaymentConfiguration: HasConversion&lt;string&gt;()),
    /// so it must be read as PaymentStatus and mapped by name - casting the column to int in SQL fails
    /// on PostgreSQL (22P02: invalid input syntax for type integer).
    /// </summary>
    private static PaymentRecordStatus MapStatus(PaymentStatus status) => status switch
    {
        PaymentStatus.Initiated => PaymentRecordStatus.Initiated,
        PaymentStatus.FundsHeld => PaymentRecordStatus.FundsHeld,
        PaymentStatus.Rejected => PaymentRecordStatus.Rejected,
        PaymentStatus.SentToBiller => PaymentRecordStatus.SentToBiller,
        PaymentStatus.Completed => PaymentRecordStatus.Completed,
        PaymentStatus.Failed => PaymentRecordStatus.Failed,
        PaymentStatus.Unknown => PaymentRecordStatus.Unknown,
        PaymentStatus.Refunded => PaymentRecordStatus.Refunded,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "No PaymentRecordStatus mapping for this payment status.")
    };
}
