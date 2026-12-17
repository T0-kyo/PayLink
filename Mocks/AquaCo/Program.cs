using System.Collections.Concurrent;
using System.Xml.Linq;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var payments = new ConcurrentDictionary<string, string>();

// 1. Inquiry Endpoint (SOAP-style XML)
app.MapPost("/api/inquiry", async (HttpContext context) =>
{
    using var reader = new StreamReader(context.Request.Body);
    var xmlString = await reader.ReadToEndAsync();

    var doc = XDocument.Parse(xmlString);
    var meterNumber = doc.Root?.Element("MeterNumber")?.Value ?? "UNKNOWN";

    var delay = Random.Shared.Next(2000, 4000);
    await Task.Delay(delay);

    var responseXml = $@"<InquiryResponse>
    <MeterNumber>{meterNumber}</MeterNumber>
    <CustomerName>Ahmed</CustomerName>
    <BillAmount>150.00</BillAmount>
    <ErrorCode>0</ErrorCode>
</InquiryResponse>";

    context.Response.ContentType = "text/xml";
    await context.Response.WriteAsync(responseXml);
});

// 2. Payment Endpoint
app.MapPost("/api/pay", async (HttpContext context, ILogger<Program> logger) =>
{
    using var reader = new StreamReader(context.Request.Body);
    var xmlString = await reader.ReadToEndAsync();

    var doc = XDocument.Parse(xmlString);
    var amountStr = doc.Root?.Element("Amount")?.Value ?? "0";
    decimal.TryParse(amountStr, out var amount);
    var reference = doc.Root?.Element("Reference")?.Value ?? string.Empty;

    logger.LogInformation($"AquaCo: Received payment ref {reference} amount {amount}");

    // Biller-side idempotency: duplicate reference returns stored XML instantly
    if (payments.TryGetValue(reference, out var existing))
    {
        logger.LogInformation($"AquaCo: Duplicate reference {reference}; returning stored result.");
        context.Response.ContentType = "text/xml";
        await context.Response.WriteAsync(existing);
        return;
    }

    var delay = Random.Shared.Next(2000, 4000);
    await Task.Delay(delay);

    string responseXml;

    if (amount > 150.00m)
    {
        // HARD CASE #3: Rejects payments above the bill amount
        responseXml = @"<PaymentResponse>
    <Status>Failed</Status>
    <ErrorCode>AQUA_99</ErrorCode>
    <Message>Payment exceeds bill amount.</Message>
</PaymentResponse>";
    }
    else
    {
        responseXml = $@"<PaymentResponse>
    <Status>Success</Status>
    <ExternalReference>AQUA-{Guid.NewGuid()}</ExternalReference>
    <ErrorCode>0</ErrorCode>
</PaymentResponse>";
    }

    if (!payments.TryAdd(reference, responseXml))
    {
        var winner = payments[reference];
        context.Response.ContentType = "text/xml";
        await context.Response.WriteAsync(winner);
        return;
    }

    context.Response.ContentType = "text/xml";
    await context.Response.WriteAsync(responseXml);
});

app.Run();