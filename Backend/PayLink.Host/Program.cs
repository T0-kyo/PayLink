using PayLink.PaymentProcessing;
using PayLink.PaymentProcessing.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPaymentProcessing();

builder.Services.AddEndpointsApiExplorer(); 
builder.Services.AddSwaggerGen();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapGet("/", () => Results.Ok(new { service = "paylink-core", status = "running" }));
app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestamp = DateTime.UtcNow }));

app.MapPaymentProcessingEndpoints();

app.Run();