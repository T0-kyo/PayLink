using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var payments = new ConcurrentDictionary<string, StoredPaymentResult>();
var injectedSettlementLines = new ConcurrentBag<SettlementLine>();

app.MapGet("/api/inquiry/{meterNumber}", async (string meterNumber, ILogger<Program> logger) =>
{
    logger.LogInformation($"ElectroCo: Inquiring for meter {meterNumber}");

    var delay = Random.Shared.Next(100, 900);
    await Task.Delay(delay);

    return Results.Ok(new
    {
        MeterNumber = meterNumber,
        CustomerName = "Sara",
        BillAmount = 350.00m,
        DueDate = DateTime.UtcNow.AddDays(10)
    });
});

app.MapPost("/api/pay", async (PaymentRequest request, ILogger<Program> logger) =>
{
    logger.LogInformation($"ElectroCo: Received payment for meter {request.MeterNumber} of {request.Amount} EGP (ref {request.Reference})");

    // Always-unknown trigger: never store, always delay 12s
    if (request.Amount == 777.77m)
    {
        logger.LogWarning("ElectroCo: 777.77 -> not storing, simulating 12 second delay on every attempt.");
        await Task.Delay(12000);
        return Results.Ok(new
        {
            TransactionId = Guid.NewGuid().ToString(),
            Status = "Paid",
            ProcessedAt = DateTime.UtcNow
        });
    }

    // Biller-side idempotency: already processed this reference -> return stored result
    if (payments.TryGetValue(request.Reference, out var existing))
    {
        logger.LogInformation($"ElectroCo: Duplicate reference {request.Reference}; returning stored result.");
        return BuildResponse(existing);
    }

    bool isPaid = request.Amount != 888.88m;
    string? failureReason = isPaid ? null : "Biller declined (mock 888.88)";

    var candidate = new StoredPaymentResult(
        request.Reference,
        request.MeterNumber,
        request.Amount,
        IsPaid: isPaid,
        TransactionId: Guid.NewGuid().ToString(),
        FailureReason: failureReason,
        ProcessedAt: DateTime.UtcNow);

    // Race-safe add: if another request beat us, use the stored winner
    if (!payments.TryAdd(request.Reference, candidate))
    {
        var winner = payments[request.Reference];
        return BuildResponse(winner);
    }

    var delay = request.Amount == 999.99m || request.Amount == 888.88m
        ? 12000
        : Random.Shared.Next(50, 200);

    if (delay >= 12000)
    {
        logger.LogWarning($"ElectroCo: {request.Amount} -> stored then simulating 12 second delay (timeout).");
    }

    await Task.Delay(delay);

    return BuildResponse(candidate);
});

app.MapGet("/api/settlement/{date}", (string date, ILogger<Program> logger) =>
{
    logger.LogInformation($"ElectroCo: Settlement file requested for {date}");

    var csv = new StringBuilder();
    csv.AppendLine("Reference,MeterNumber,Amount,Status");

    foreach (var p in payments.Values.OrderBy(p => p.ProcessedAt))
    {
        csv.AppendLine(
            $"{p.Reference},{p.MeterNumber}," +
            $"{p.Amount.ToString("0.00", CultureInfo.InvariantCulture)}," +
            $"{(p.IsPaid ? "Paid" : "Failed")}");
    }

    foreach (var line in injectedSettlementLines)
    {
        csv.AppendLine(
            $"{line.Reference},{line.MeterNumber}," +
            $"{line.Amount.ToString("0.00", CultureInfo.InvariantCulture)}," +
            $"{line.Status}");
    }

    return Results.Text(csv.ToString(), "text/csv");
});

// HARD CASE #7 test hook: inject a settlement line (e.g. Paid for a ref PayLink has as Failed)
app.MapPost("/api/settlement/inject", (SettlementLine line, ILogger<Program> logger) =>
{
    injectedSettlementLines.Add(line);
    logger.LogWarning($"ElectroCo: Injected settlement line for {line.Reference} ({line.Status}).");
    return Results.Ok(new { message = "Settlement line injected." });
});

app.Run();

static IResult BuildResponse(StoredPaymentResult stored)
{
    if (stored.IsPaid)
    {
        return Results.Ok(new
        {
            TransactionId = stored.TransactionId,
            Status = "Paid",
            ProcessedAt = stored.ProcessedAt
        });
    }

    return Results.BadRequest(new
    {
        Status = "Failed",
        Reason = stored.FailureReason
    });
}

public record PaymentRequest(string MeterNumber, decimal Amount, string Reference);

public record StoredPaymentResult(
    string Reference,
    string MeterNumber,
    decimal Amount,
    bool IsPaid,
    string? TransactionId,
    string? FailureReason,
    DateTime ProcessedAt);

public record SettlementLine(
    string Reference,
    string MeterNumber,
    decimal Amount,
    string Status);