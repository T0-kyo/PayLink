using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Data;
using PayLink.Contracts.Payments;
using PayLink.Contracts.Reconciliation;
using PayLink.Reconciliation.Configurations;
using PayLink.Reconciliation.Domain;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;

namespace PayLink.Reconciliation.Application;

/// <summary>
/// Compares one biller's settlement file with PayLink's own records for one business day (FR-26, brief step 9).
///
/// Rules it enforces:
///  - Unknown + biller says paid      -> finalized to Completed through IPaymentCallbackService.
///  - Unknown + biller says refused   -> finalized to Failed and refunded through IPaymentCallbackService.
///  - Unknown + absent from the file  -> Failed and refunded: the biller never got the money.
///  - Completed + biller says refused -> flagged for support, payment untouched (hard case 7).
///  - Failed/Refunded + biller says paid -> flagged for support, payment untouched (hard case 7).
///  - Amount disagreement             -> flagged, never finalized automatically.
///
/// It never touches the PAYMENTS table: reads go through IPaymentReconciliationReader and every
/// payment change goes through IPaymentCallbackService, which owns that table.
/// </summary>
internal sealed class ReconciliationService(
    IApplicationDbContext db,
    ISettlementGateway settlementGateway,
    ISettlementFileParser settlementParser,
    IPaymentReconciliationReader paymentReader,
    IPaymentCallbackService paymentCallbacks,
    IOptions<ReconciliationSettings> options,
    TimeProvider clock,
    ILogger<ReconciliationService> logger)
{
    private readonly ReconciliationSettings _settings = options.Value;

    public async Task<ReconciliationRunResult> RunAsync(
        string billerCode,
        DateOnly businessDate,
        bool force = false,
        CancellationToken ct = default)
    {
        var code = Normalize(billerCode);
        var now = Now();

        if (!settlementParser.CanParse(code))
            throw new DomainException($"No settlement file format is registered for biller '{code}'.");

        if (!force)
        {
            var existing = await FindReconciledFileAsync(code, businessDate, ct);
            if (existing is not null)
            {
                var counts = await CountItemsAsync(existing.Id, ct);
                logger.LogInformation(
                    "Reconciliation for {BillerCode} on {BusinessDate} already ran; skipping.",
                    code, businessDate);

                return ReconciliationRunResult.AlreadyDone(code, businessDate, existing.LineCount,
                    counts.Matched, counts.FinalizedCompleted, counts.FinalizedFailed, counts.Refunded, counts.Discrepancies);
            }
        }

        string content;

        try
        {
            content = await settlementGateway.FetchSettlementFileAsync(code, ToUtcDate(businessDate), ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not fetch the settlement file for {BillerCode} on {BusinessDate}.", code, businessDate);

            await StoreFailedFileAsync(code, businessDate, ex.Message, now, ct);

            return new ReconciliationRunResult(code, businessDate, SettlementFileStatus.Failed,
                0, 0, 0, 0, 0, 0, AlreadyReconciled: false, Error: ex.Message);
        }

        IReadOnlyList<BillerSettlementLine> parsedLines;

        try
        {
            parsedLines = settlementParser.Parse(code, content);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not parse the settlement file for {BillerCode} on {BusinessDate}.", code, businessDate);

            await StoreFailedFileAsync(code, businessDate, ex.Message, now, ct);

            return new ReconciliationRunResult(code, businessDate, SettlementFileStatus.Failed,
                0, 0, 0, 0, 0, 0, AlreadyReconciled: false, Error: ex.Message);
        }

        // An empty or header-only file would make every payment of the day look absent from it, which
        // fails and refunds every Unknown payment and flags every Completed one. Refuse and flag instead.
        if (parsedLines.Count == 0)
        {
            const string reason =
                "Settlement file has no data rows; refusing to reconcile so no payment is finalized against it.";

            logger.LogError("Empty settlement file for {BillerCode} on {BusinessDate}: {Reason}", code, businessDate, reason);

            await StoreFailedFileAsync(code, businessDate, reason, now, ct);

            return new ReconciliationRunResult(code, businessDate, SettlementFileStatus.Failed,
                0, 0, 0, 0, 0, 0, AlreadyReconciled: false, Error: reason);
        }

        var outcomes = new List<LineOutcome>(parsedLines.Count);
        var referencesInFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in parsedLines)
        {
            referencesInFile.Add(line.Reference);
            outcomes.Add(await CompareLineAsync(code, businessDate, line, ct));
        }

        var window = BusinessDayWindow(businessDate);
        var paymentsInDay = await paymentReader.GetPaymentsInWindowAsync(code, window.FromUtc, window.ToUtc, ct);

        foreach (var payment in paymentsInDay)
        {
            if (referencesInFile.Contains(payment.PaymentId.ToString()))
                continue;

            var missing = await HandlePaymentMissingFromFileAsync(code, businessDate, payment, ct);

            if (missing is not null)
                outcomes.Add(missing);
        }

        if (force)
            await RemoveExistingAsync(code, businessDate, ct);

        var file = new SettlementFile(code, businessDate, parsedLines.Count, now);
        db.Set<SettlementFile>().Add(file);

        foreach (var outcome in outcomes)
        {
            db.Set<SettlementLine>().Add(new SettlementLine(
                file.Id,
                outcome.Reference,
                outcome.Amount,
                outcome.IsPaid,
                outcome.PaymentId));

            db.Set<ReconciliationItem>().Add(new ReconciliationItem(
                file.Id,
                outcome.PaymentId,
                outcome.Reference,
                outcome.Kind,
                outcome.Detail,
                outcome.Amount));
        }

        await db.SaveChangesAsync(ct);

        var result = new ReconciliationRunResult(
            code,
            businessDate,
            SettlementFileStatus.Reconciled,
            parsedLines.Count,
            outcomes.Count(o => o.Kind == ReconciliationItemKind.Matched),
            outcomes.Count(o => o.Kind == ReconciliationItemKind.FinalizedCompleted),
            outcomes.Count(o => o.Kind == ReconciliationItemKind.FinalizedFailed),
            outcomes.Count(o => o.Kind == ReconciliationItemKind.RefundedNotInSettlement),
            outcomes.Count(o => o.Kind.IsDiscrepancy()),
            AlreadyReconciled: false,
            Error: null);

        logger.LogInformation(
            "Reconciliation for {BillerCode} on {BusinessDate}: {Lines} line(s), {Discrepancies} discrepancy(ies).",
            code, businessDate, parsedLines.Count, result.DiscrepancyCount);

        return result;
    }

    private async Task<LineOutcome> CompareLineAsync(
        string billerCode,
        DateOnly businessDate,
        BillerSettlementLine line,
        CancellationToken ct)
    {
        var amount = line.Amount is { } value ? new Money(value) : (Money?)null;

        if (!Guid.TryParse(line.Reference, out var paymentId))
            return LineOutcome.Discrepancy(line.Reference, null, ReconciliationItemKind.UnknownReference,
                $"The file reference '{line.Reference}' is not a PayLink payment id.", amount, line.IsPaid);

        var payment = await paymentReader.GetByIdAsync(paymentId, ct);

        if (payment is null)
            return LineOutcome.Discrepancy(line.Reference, null, ReconciliationItemKind.UnknownReference,
                $"The file lists payment {paymentId} but PayLink has no such payment.", amount, line.IsPaid);

        if (!payment.BillerCode.Equals(billerCode, StringComparison.OrdinalIgnoreCase))
            return LineOutcome.Discrepancy(line.Reference, payment.PaymentId, ReconciliationItemKind.UnknownReference,
                $"Payment {paymentId} belongs to {payment.BillerCode}, not {billerCode}.", amount, line.IsPaid);

        // Amount disagreement: never finalize on it, a human has to look (exact decimal comparison).
        if (amount is { } fileAmount && fileAmount.Amount != payment.Amount)
            return LineOutcome.Discrepancy(line.Reference, payment.PaymentId, ReconciliationItemKind.AmountMismatch,
                $"The file reports {fileAmount} but PayLink charged {new Money(payment.Amount)}.", fileAmount, line.IsPaid);

        switch (payment.Status)
        {
            case PaymentRecordStatus.Unknown when line.IsPaid:
                await paymentCallbacks.HandleBillerCallbackAsync(
                    payment.PaymentId, BillerPaymentOutcome.Completed, line.Reference, null, ct);

                return LineOutcome.Finalized(line.Reference, payment.PaymentId, ReconciliationItemKind.FinalizedCompleted,
                    "The biller confirmed the payment in its settlement file; the payment is now Completed.", amount);

            case PaymentRecordStatus.Unknown:
                await paymentCallbacks.HandleBillerCallbackAsync(
                    payment.PaymentId,
                    BillerPaymentOutcome.Failed,
                    line.Reference,
                    $"Biller settlement file for {businessDate:yyyy-MM-dd} does not include this payment.",
                    ct);

                return LineOutcome.Finalized(line.Reference, payment.PaymentId, ReconciliationItemKind.FinalizedFailed,
                    "The biller refused the payment in its settlement file; the hold was released.", amount);

            case PaymentRecordStatus.Completed when line.IsPaid:
                return LineOutcome.Matched(line.Reference, payment.PaymentId, amount, line.IsPaid);

            case PaymentRecordStatus.Completed:
                return LineOutcome.Discrepancy(line.Reference, payment.PaymentId, ReconciliationItemKind.StatusMismatch,
                    "PayLink has the payment as Completed but the biller's file does not list it as paid.", amount, line.IsPaid);

            case PaymentRecordStatus.Failed or PaymentRecordStatus.Refunded when line.IsPaid:
                return LineOutcome.Discrepancy(line.Reference, payment.PaymentId, ReconciliationItemKind.StatusMismatch,
                    $"PayLink has the payment as {payment.Status} but the biller's file lists it as paid. Support must review.",
                    amount, line.IsPaid);

            default:
                // Rejected / in-flight: nothing to compare when the biller does not report it as paid.
                return line.IsPaid
                    ? LineOutcome.Discrepancy(line.Reference, payment.PaymentId, ReconciliationItemKind.StatusMismatch,
                        $"PayLink has the payment as {payment.Status} but the biller's file lists it as paid.", amount, line.IsPaid)
                    : LineOutcome.Matched(line.Reference, payment.PaymentId, amount, line.IsPaid);
        }
    }

    private async Task<LineOutcome?> HandlePaymentMissingFromFileAsync(
        string billerCode,
        DateOnly businessDate,
        PaymentRecord payment,
        CancellationToken ct)
    {
        var amount = new Money(payment.Amount);

        switch (payment.Status)
        {
            case PaymentRecordStatus.Unknown:
                await paymentCallbacks.HandleBillerCallbackAsync(
                    payment.PaymentId,
                    BillerPaymentOutcome.Failed,
                    null,
                    $"Not found in the {billerCode} settlement file for {businessDate:yyyy-MM-dd}.",
                    ct);

                return LineOutcome.Finalized(payment.PaymentId.ToString(), payment.PaymentId,
                    ReconciliationItemKind.RefundedNotInSettlement,
                    $"The {billerCode} settlement file does not list this payment; it is now Failed and refunded.",
                    amount);

            case PaymentRecordStatus.Completed:
                return LineOutcome.Discrepancy(payment.PaymentId.ToString(), payment.PaymentId,
                    ReconciliationItemKind.CompletedNotInSettlement,
                    $"PayLink completed this payment but the {billerCode} settlement file does not list it. Support must review.",
                    amount,
                    isPaid: true);

            default:
                return null;
        }
    }

    private async Task<SettlementFile?> FindReconciledFileAsync(string billerCode, DateOnly businessDate, CancellationToken ct) =>
        await db.Set<SettlementFile>()
            .AsNoTracking()
            .Where(f => f.BillerCode == billerCode
                     && f.BusinessDate == businessDate
                     && f.Status == SettlementFileStatus.Reconciled)
            .OrderByDescending(f => f.CreatedAt)
            .FirstOrDefaultAsync(ct);

    private async Task StoreFailedFileAsync(
        string billerCode,
        DateOnly businessDate,
        string error,
        DateTime now,
        CancellationToken ct)
    {
        // One row per biller per business day (unique index), so a retried run updates the failed row
        // instead of inserting a duplicate. A file that already reconciled is never overwritten.
        var existing = await db.Set<SettlementFile>()
            .FirstOrDefaultAsync(f => f.BillerCode == billerCode && f.BusinessDate == businessDate, ct);

        if (existing is not null)
        {
            if (existing.Status == SettlementFileStatus.Failed)
            {
                existing.MarkFailed(error, now);
                await db.SaveChangesAsync(ct);
            }

            return;
        }

        var failed = SettlementFile.Failed(billerCode, businessDate, error, now);
        db.Set<SettlementFile>().Add(failed);
        await db.SaveChangesAsync(ct);
    }

    private async Task RemoveExistingAsync(string billerCode, DateOnly businessDate, CancellationToken ct)
    {
        var existing = await db.Set<SettlementFile>()
            .Where(f => f.BillerCode == billerCode && f.BusinessDate == businessDate)
            .ToListAsync(ct);

        foreach (var file in existing)
        {
            var lines = await db.Set<SettlementLine>().Where(l => l.SettlementFileId == file.Id).ToListAsync(ct);
            var items = await db.Set<ReconciliationItem>().Where(i => i.SettlementFileId == file.Id).ToListAsync(ct);

            db.Set<SettlementLine>().RemoveRange(lines);
            db.Set<ReconciliationItem>().RemoveRange(items);
            db.Set<SettlementFile>().Remove(file);
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task<(int Matched, int FinalizedCompleted, int FinalizedFailed, int Refunded, int Discrepancies)>
        CountItemsAsync(Guid settlementFileId, CancellationToken ct)
    {
        var kinds = await db.Set<ReconciliationItem>()
            .AsNoTracking()
            .Where(i => i.SettlementFileId == settlementFileId)
            .Select(i => i.Kind)
            .ToListAsync(ct);

        return (
            kinds.Count(k => k == ReconciliationItemKind.Matched),
            kinds.Count(k => k == ReconciliationItemKind.FinalizedCompleted),
            kinds.Count(k => k == ReconciliationItemKind.FinalizedFailed),
            kinds.Count(k => k == ReconciliationItemKind.RefundedNotInSettlement),
            kinds.Count(k => k.IsDiscrepancy()));
    }

    /// <summary>UTC window covering one local business day.</summary>
    private (DateTime FromUtc, DateTime ToUtc) BusinessDayWindow(DateOnly businessDate)
    {
        var zone = ResolveTimeZone();
        var startLocal = businessDate.ToDateTime(TimeOnly.MinValue);
        var endLocal = startLocal.AddDays(1);

        return (ToUtc(startLocal, zone), ToUtc(endLocal, zone));
    }

    private TimeZoneInfo ResolveTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(_settings.TimeZoneId);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            logger.LogWarning(ex, "Unknown time zone {TimeZoneId}; reconciliation will use UTC.", _settings.TimeZoneId);
            return TimeZoneInfo.Utc;
        }
    }

    private static DateTime ToUtc(DateTime local, TimeZoneInfo zone) =>
        DateTime.SpecifyKind(local - zone.GetUtcOffset(local), DateTimeKind.Utc);

    private static DateTime ToUtcDate(DateOnly businessDate) =>
        DateTime.SpecifyKind(businessDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);

    private static string Normalize(string billerCode)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new DomainException("Biller code is required.");

        return billerCode.Trim().ToUpperInvariant();
    }

    private DateTime Now() => clock.GetUtcNow().UtcDateTime;

    /// <summary>The decision for one line, before it is written to the database.</summary>
    private sealed record LineOutcome(
        string Reference,
        Guid? PaymentId,
        ReconciliationItemKind Kind,
        string Detail,
        Money? Amount,
        bool IsPaid)
    {
        public static LineOutcome Matched(string reference, Guid paymentId, Money? amount, bool isPaid) =>
            new(reference, paymentId, ReconciliationItemKind.Matched, "PayLink and the biller agree.", amount, isPaid);

        public static LineOutcome Finalized(
            string reference, Guid paymentId, ReconciliationItemKind kind, string detail, Money? amount) =>
            new(reference, paymentId, kind, detail, amount, kind == ReconciliationItemKind.FinalizedCompleted);

        public static LineOutcome Discrepancy(
            string reference, Guid? paymentId, ReconciliationItemKind kind, string detail, Money? amount, bool isPaid) =>
            new(reference, paymentId, kind, detail, amount, isPaid);
    }
}
