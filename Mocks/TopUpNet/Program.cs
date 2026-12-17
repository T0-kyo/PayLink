using System.Collections.Concurrent;
using System.Net.Http.Json;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient();

var app = builder.Build();

var requests = new ConcurrentDictionary<string, StoredTopUp>();

app.MapPost("/api/pay", async (TopUpRequest request, IHttpClientFactory httpClientFactory, ILogger<Program> logger) =>
{
    logger.LogInformation($"TopUpNet: Received top-up request for {request.PhoneNumber} of {request.Amount} EGP (ref {request.PaymentReference})");

    var stored = requests.GetOrAdd(
        request.PaymentReference,
        _ => new StoredTopUp(
            ExternalReference: $"TU-{Guid.NewGuid().ToString()[..8]}",
            EventId: Guid.NewGuid().ToString()));

    _ = Task.Run(async () =>
    {
        await Task.Delay(5000);
        var client = httpClientFactory.CreateClient();

        var payload = new
        {
            EventId = stored.EventId,
            PaymentReference = request.PaymentReference,
            ExternalReference = stored.ExternalReference,
            Status = "Success",
            Amount = request.Amount
        };

        try
        {
            logger.LogInformation($"TopUpNet: Sending callback to {request.CallbackUrl}...");
            await client.PostAsJsonAsync(request.CallbackUrl, payload);

            // HARD CASE #6: duplicate callback with the same EventId
            logger.LogWarning($"TopUpNet: Sending DUPLICATE callback to {request.CallbackUrl}...");
            await client.PostAsJsonAsync(request.CallbackUrl, payload);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "TopUpNet: Failed to send callback to PayLink.");
        }
    });

    return Results.Accepted(value: new
    {
        Message = "Top-up accepted. You will receive a callback shortly.",
        ExternalReference = stored.ExternalReference
    });
});

app.Run();

public record TopUpRequest(
    string PhoneNumber,
    decimal Amount,
    string PaymentReference,
    string CallbackUrl);

public record StoredTopUp(string ExternalReference, string EventId);