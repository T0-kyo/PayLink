using System.Net;
using System.Text;
using System.Xml.Linq;
using PayLink.BillerIntegration.Configuration;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerIntegration.Infrastructure.Adapters;

public class AquaCoAdapter : IBillerAdapter, IInquiryAdapter
{
    private readonly IHttpClientFactory _httpClientFactory;

    public AquaCoAdapter(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public string BillerCode => "AQUA";

    public async Task<Money> InquireAsync(string customerReference, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(customerReference))
            throw new BillerValidationException("Customer reference cannot be empty.");

        var client = _httpClientFactory.CreateClient(BillerClientNames.AquaCo);

        // Build SOAP XML Payload
        var xmlPayload = $"<InquiryRequest><MeterNumber>{customerReference}</MeterNumber></InquiryRequest>";
        var content = new StringContent(xmlPayload, Encoding.UTF8, "text/xml");

        var response = await client.PostAsync("/api/inquiry", content, ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new BillerInquiryFailedException($"Meter number '{customerReference}' was not found at AquaCo.");

        if (!response.IsSuccessStatusCode)
            throw new BillerServiceUnavailableException("AquaCo");

        var xmlResponse = await response.Content.ReadAsStringAsync(ct);

        // Parse the XML response
        var doc = XDocument.Parse(xmlResponse);
        var amountStr = doc.Root?.Element("BillAmount")?.Value;

        if (decimal.TryParse(amountStr, out var amount))
            return new Money(amount);

        throw new BillerServiceUnavailableException("AquaCo"); // Fallback if XML is malformed
    }

    public async Task<BillerPaymentResult> PayAsync(Guid paymentId, string customerReference, Money amount, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(customerReference))
            throw new BillerValidationException("Customer reference cannot be empty.");

        if (amount is null || amount.Amount <= 0)
            throw new BillerValidationException("Amount must be greater than zero.");

        var client = _httpClientFactory.CreateClient(BillerClientNames.AquaCo);

        // Build SOAP XML Payload
        var xmlPayload = $"<PaymentRequest><MeterNumber>{customerReference}</MeterNumber><Amount>{amount.Amount}</Amount><Reference>{paymentId}</Reference></PaymentRequest>";
        var content = new StringContent(xmlPayload, Encoding.UTF8, "text/xml");

        HttpResponseMessage response;
        try
        {
            response = await client.PostAsync("/api/pay", content, ct);
        }
        catch (TaskCanceledException)
        {
            return new BillerPaymentResult(BillerPaymentOutcome.Unknown, FailureReason: "Request timed out.");
        }

        // Return Failed Result for HTTP errors (so the Orchestrator can Refund)
        if (response.StatusCode == HttpStatusCode.NotFound)
            return new BillerPaymentResult(BillerPaymentOutcome.Failed, FailureReason: "HTTP 404");

        if (!response.IsSuccessStatusCode)
            return new BillerPaymentResult(BillerPaymentOutcome.Failed, FailureReason: "HTTP 500");

        var xmlResponse = await response.Content.ReadAsStringAsync(ct);

        XDocument doc;

        try
        {
            doc = XDocument.Parse(xmlResponse);
        }
        catch (System.Xml.XmlException ex)
        {
            // The biller accepted the payment but we cannot read its answer: never finalize it as
            // Failed, which would release the hold and refund a payment AquaCo may have taken.
            return new BillerPaymentResult(
                BillerPaymentOutcome.Unknown,
                FailureReason: $"Unreadable success response from AquaCo: {ex.Message}");
        }

        var status = doc.Root?.Element("Status")?.Value;

        if (status is null)
            return new BillerPaymentResult(
                BillerPaymentOutcome.Unknown,
                FailureReason: "Unreadable success response from AquaCo: no Status element.");

        if (status.Equals("Success", StringComparison.OrdinalIgnoreCase))
        {
            var extRef = doc.Root?.Element("ExternalReference")?.Value;
            return new BillerPaymentResult(BillerPaymentOutcome.Completed, extRef);
        }
        else
        {
            // Hard Case #3: AquaCo rejects the payment (e.g., overpayment)
            var errorCode = doc.Root?.Element("ErrorCode")?.Value;
            var message = doc.Root?.Element("Message")?.Value ?? errorCode ?? "Biller rejected payment.";
            return new BillerPaymentResult(BillerPaymentOutcome.Failed, FailureReason: message);
        }
    }
}