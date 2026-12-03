using PayLink.Api.Modules.PaymentProcessing;
using PayLink.Api.Modules.PaymentProcessing.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPaymentProcessing();

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new { service = "paylink-core", status = "running" }));
app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestamp = DateTime.UtcNow }));

app.MapPaymentProcessingEndpoints();

app.Run();