using System.Net.Http.Json;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient(); 

var app = builder.Build();

app.MapPost("/api/pay", async (TopUpRequest request, IHttpClientFactory httpClientFactory, ILogger<Program> logger) =>
{
    logger.LogInformation($"TopUpNet: Received top-up request for {request.PhoneNumber} of {request.Amount} EGP");

    // TopUpNet generates its OWN external reference
    var topUpNetExternalRef = $"TU-{Guid.NewGuid().ToString()[..8]}";

    _ = Task.Run(async () =>
    {
        await Task.Delay(5000);
        var client = httpClientFactory.CreateClient();
        
        var payload = new 
        { 
            EventId = Guid.NewGuid().ToString(), // Unique ID for the callback event itself (for deduplication)
            PaymentReference = request.PaymentReference, // PayLink's ID (so we know which payment to update)
            ExternalReference = topUpNetExternalRef, // TopUpNet's ID (for auditing)
            Status = "Success",
            Amount = request.Amount
        };

        try
        {
            logger.LogInformation($"TopUpNet: Sending callback to {request.CallbackUrl}...");
            await client.PostAsJsonAsync(request.CallbackUrl, payload);
            
            logger.LogWarning($"TopUpNet: Sending DUPLICATE callback to {request.CallbackUrl}...");
            await client.PostAsJsonAsync(request.CallbackUrl, payload);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "TopUpNet: Failed to send callback to PayLink.");
        }
    });

    // Return the ExternalReference in the 202 Accepted response
    return Results.Accepted(value: new 
    { 
        Message = "Top-up accepted. You will receive a callback shortly.",
        ExternalReference = topUpNetExternalRef
    });
});

app.Run();

public record TopUpRequest(
    string PhoneNumber, 
    decimal Amount, 
    string PaymentReference, // PayLink's unique ID for this payment attempt
    string CallbackUrl);