using System.Xml.Linq;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// 1. Inquiry Endpoint (SOAP-style XML)
app.MapPost("/api/inquiry", async (HttpContext context) =>
{
    using var reader = new StreamReader(context.Request.Body);
    var xmlString = await reader.ReadToEndAsync();
    
    // Parse the incoming XML to get the meter number
    var doc = XDocument.Parse(xmlString);
    var meterNumber = doc.Root?.Element("MeterNumber")?.Value ?? "UNKNOWN";

    var delay = Random.Shared.Next(2000, 4000);
    await Task.Delay(delay);

    // Return XML response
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
app.MapPost("/api/pay", async (HttpContext context) =>
{
    // Add the 2 to 4 second delay to simulate AquaCo's slow network
    var delay = Random.Shared.Next(2000, 4000);
    await Task.Delay(delay);

    using var reader = new StreamReader(context.Request.Body);
    var xmlString = await reader.ReadToEndAsync();
    
    var doc = XDocument.Parse(xmlString);
    var amountStr = doc.Root?.Element("Amount")?.Value ?? "0";
    decimal.TryParse(amountStr, out var amount);

    // HARD CASE #3: Rejects payments above the bill amount (e.g., bill is 150)
    if (amount > 150.00m)
    {
        var errorXml = @"<PaymentResponse>
    <Status>Failed</Status>
    <ErrorCode>AQUA_99</ErrorCode>
    <Message>Payment exceeds bill amount.</Message>
</PaymentResponse>";
        
        context.Response.ContentType = "text/xml";
        await context.Response.WriteAsync(errorXml);
        return;
    }

    var successXml = $@"<PaymentResponse>
    <Status>Success</Status>
    <ExternalReference>AQUA-{Guid.NewGuid()}</ExternalReference>
    <ErrorCode>0</ErrorCode>
</PaymentResponse>";

    context.Response.ContentType = "text/xml";
    await context.Response.WriteAsync(successXml);
});


app.Run();