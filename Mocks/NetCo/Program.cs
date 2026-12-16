using System.Collections.Concurrent;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var uploadedPayments = new ConcurrentDictionary<string, string>();

// 1. Upload Endpoint (PayLink sends us the CSV)
app.MapPost("/api/batch/upload", async (HttpRequest request, ILogger<Program> logger) =>
{
    using var reader = new StreamReader(request.Body);
    var csvContent = await reader.ReadToEndAsync();

    var lines = csvContent.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    foreach (var line in lines.Skip(1))
    {
        var parts = line.Trim().Split(',');
        if (parts.Length < 1 || string.IsNullOrWhiteSpace(parts[0])) continue;

        var reference = parts[0].Trim();
        uploadedPayments.TryAdd(reference, "Success");
    }

    logger.LogInformation($"NetCo: Received CSV batch; stored references: {uploadedPayments.Count}");

    return Results.Ok(new { Message = "Batch received successfully. Result will be available tomorrow." });
});

// 2. Download Endpoint (PayLink fetches the result file later)
app.MapGet("/api/batch/result/{date}", (string date, ILogger<Program> logger) =>
{
    logger.LogInformation($"NetCo: Result file requested for {date}");

    var csvResult = new StringBuilder();
    csvResult.AppendLine("Reference,Status,Message");

    foreach (var kvp in uploadedPayments.OrderBy(k => k.Key))
    {
        csvResult.AppendLine($"{kvp.Key},{kvp.Value},Paid");
    }

    return Results.Text(csvResult.ToString(), "text/csv");
});

app.Run();