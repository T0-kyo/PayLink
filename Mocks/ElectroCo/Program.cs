using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var signingSecret = builder.Configuration["Billers:ElectroCoSigningSecret"] ?? "electroco-v2-dev-secret";
var payments = new ConcurrentDictionary<string, StoredPaymentResult>();
var injectedSettlementLines = new ConcurrentBag<SettlementLine>();

app.MapGet("/api/inquiry/{meterNumber}", async (string meterNumber, HttpRequest httpRequest, ILogger<Program> logger) =>
{
    if (!HasValidSignature(httpRequest, $"GET:/api/inquiry/{meterNumber}", signingSecret))
        return Results.Unauthorized();

    logger.LogInformation("ElectroCo v2: Inquiring for meter {MeterNo}", meterNumber);

    var delay = Random.Shared.Next(100, 900);
    await Task.Delay(delay);

    return Results.Ok(new
    {
        meter_no = meterNumber,
        customer_name = "Sara",
        amount_piasters = 35000L,
        due_date = DateTime.UtcNow.AddDays(10)
    });
});

app.MapPost("/api/pay", async (HttpRequest httpRequest, ILogger<Program> logger) =>
{
    using var reader = new StreamReader(httpRequest.Body, Encoding.UTF8);
    var rawBody = await reader.ReadToEndAsync();

    if (!HasValidSignature(httpRequest, rawBody, signingSecret))
        return Results.Unauthorized();

    var request = JsonSerializer.Deserialize<PaymentRequest>(rawBody);
    if (request is null || string.IsNullOrWhiteSpace(request.MeterNo) || string.IsNullOrWhiteSpace(request.Reference))
        return Results.BadRequest(new { status = "Failed", reason = "Invalid v2 payment request." });

    logger.LogInformation(
        "ElectroCo v2: Received payment for meter {MeterNo} of {AmountPiasters} piasters (ref {Reference})",
        request.MeterNo, request.AmountPiasters, request.Reference);

    // Always-unknown trigger: never store, always delay 12s (777.77 EGP = 77777 piasters)
    if (request.AmountPiasters == 77777L)
    {
        logger.LogWarning("ElectroCo v2: 77777 piasters -> not storing, simulating 12 second delay on every attempt.");
        await Task.Delay(12000);
        return Results.Ok(new
        {
            transaction_id = Guid.NewGuid().ToString(),
            status = "Paid",
            processed_at = DateTime.UtcNow
        });
    }

    // Biller-side idempotency: already processed this reference -> return stored result
    if (payments.TryGetValue(request.Reference, out var existing))
    {
        logger.LogInformation("ElectroCo v2: Duplicate reference {Reference}; returning stored result.", request.Reference);
        return BuildResponse(existing);
    }

    bool isPaid = request.AmountPiasters != 88888L;
    string? failureReason = isPaid ? null : "Biller declined (mock 88888 piasters)";

    var candidate = new StoredPaymentResult(
        request.Reference,
        request.MeterNo,
        request.AmountPiasters,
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

    var delay = request.AmountPiasters == 99999L || request.AmountPiasters == 88888L
        ? 12000
        : Random.Shared.Next(50, 200);

    if (delay >= 12000)
    {
        logger.LogWarning("ElectroCo v2: {AmountPiasters} piasters -> stored then simulating 12 second delay (timeout).", request.AmountPiasters);
    }

    await Task.Delay(delay);

    return BuildResponse(candidate);
});

app.MapGet("/api/settlement/{date}", (string date, HttpRequest httpRequest, ILogger<Program> logger) =>
{
    if (!HasValidSignature(httpRequest, $"GET:/api/settlement/{date}", signingSecret))
        return Results.Unauthorized();

    logger.LogInformation("ElectroCo v2: Settlement file requested for {Date}", date);

    var csv = new StringBuilder();
    csv.AppendLine("Reference,MeterNumber,Amount,Status");

    foreach (var p in payments.Values.OrderBy(p => p.ProcessedAt))
    {
        csv.AppendLine(
            $"{p.Reference},{p.MeterNo}," +
            $"{(p.AmountPiasters / 100m).ToString("0.00", CultureInfo.InvariantCulture)}," +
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
    logger.LogWarning("ElectroCo v2: Injected settlement line for {Reference} ({Status}).", line.Reference, line.Status);
    return Results.Ok(new { message = "Settlement line injected." });
});

app.Run();

static bool HasValidSignature(HttpRequest request, string payload, string secret)
{
    if (!request.Headers.TryGetValue("X-Signature", out var values))
        return false;

    var provided = values.ToString();
    if (string.IsNullOrWhiteSpace(provided))
        return false;

    var key = Encoding.UTF8.GetBytes(secret);
    var data = Encoding.UTF8.GetBytes(payload);
    var expected = Convert.ToHexStringLower(HMACSHA256.HashData(key, data));

    return CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(expected),
        Encoding.UTF8.GetBytes(provided.ToLowerInvariant()));
}

static IResult BuildResponse(StoredPaymentResult stored)
{
    if (stored.IsPaid)
    {
        return Results.Ok(new
        {
            transaction_id = stored.TransactionId,
            status = "Paid",
            processed_at = stored.ProcessedAt
        });
    }

    return Results.BadRequest(new
    {
        status = "Failed",
        reason = stored.FailureReason
    });
}

public record PaymentRequest(
    [property: JsonPropertyName("meter_no")] string MeterNo,
    [property: JsonPropertyName("amount_piasters")] long AmountPiasters,
    [property: JsonPropertyName("reference")] string Reference);

public record StoredPaymentResult(
    string Reference,
    string MeterNo,
    long AmountPiasters,
    bool IsPaid,
    string? TransactionId,
    string? FailureReason,
    DateTime ProcessedAt);

public record SettlementLine(
    string Reference,
    string MeterNumber,
    decimal Amount,
    string Status);
