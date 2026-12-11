using System.Text;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// 1. Upload Endpoint (PayLink sends us the CSV)
app.MapPost("/api/batch/upload", async (HttpRequest request, ILogger<Program> logger) =>
{
    using var reader = new StreamReader(request.Body);
    var csvContent = await reader.ReadToEndAsync();

    logger.LogInformation("NetCo: Received CSV batch upload from PayLink.");
    
    // In a real system, we would save this file to disk and process it overnight.
    // For the mock, we just acknowledge receipt.
    
    return Results.Ok(new { Message = "Batch received successfully. Result will be available tomorrow." });
});

// 2. Download Endpoint (PayLink fetches the result file later)
app.MapGet("/api/batch/result/{date}", (string date) =>
{
    // Simulate the "next morning" result file
    var csvResult = new StringBuilder();
    csvResult.AppendLine("Reference,Status,Message");
    
    // A successful payment
    csvResult.AppendLine("NET-1111,Success,Paid");
    
    // HARD CASE #7 SIMULATION: A payment NetCo failed, but PayLink might think succeeded
    csvResult.AppendLine("NET-9999,Failed,Insufficient funds at NetCo");

    return Results.Text(csvResult.ToString(), "text/csv");
});

app.Run();