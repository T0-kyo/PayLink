using System.Text;


var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();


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
    logger.LogInformation($"ElectroCo: Received payment for meter {request.MeterNumber} of {request.Amount} EGP");
    
    // HARD CASE #2 SIMULATION: 
    // If the amount is 999.99, simulate the 12-second timeout
    if (request.Amount == 999.99m)
    {
        logger.LogWarning("ElectroCo: Simulating 12 second timeout!");
        await Task.Delay(12000);
    }

    return Results.Ok(new
    {
        TransactionId = Guid.NewGuid().ToString(),
        Status = "Paid",
        ProcessedAt = DateTime.UtcNow
    });
});


app.MapGet("/api/settlement/{date}", (string date) =>
{
    // In a real system, this would read from a database and generate a CSV.
    // Here, we just return a hardcoded CSV representing what ElectroCo thinks it received.
    var csv = new StringBuilder();
    csv.AppendLine("Reference,MeterNumber,Amount,Status");
    
    // Let's add a payment that PayLink definitely knows about
    csv.AppendLine("EXT-1111,12345,350.00,Paid");
    
    // Let's add a fake payment that PayLink DOES NOT know about. 
    // This will trigger HARD CASE #7 (Settlement lists a payment PayLink has as Failed or doesn't exist).
    csv.AppendLine("EXT-9999,99999,150.00,Paid"); 

    return Results.Text(csv.ToString(), "text/csv");
});



app.Run();

public record PaymentRequest(string MeterNumber, decimal Amount, string Reference);