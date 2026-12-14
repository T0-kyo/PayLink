using System.Net;
using System.Net.Http.Json;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerIntegration.Infrastructure.Adapters;

public class TopUpNetAdapter : IBillerAdapter
{
    private readonly IHttpClientFactory _httpClientFactory;
    // We will move this to Options in the DI setup later
    private const string CallbackUrl = "http://paylink-core:8080/api/billers/callback"; 

    public TopUpNetAdapter(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public string BillerCode => "TOPUP";

    public async Task<BillerPaymentResult> PayAsync(Guid paymentId, string customerReference, Money amount, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(customerReference))
            throw new BillerValidationException("Phone number cannot be empty.");
        
        if (amount is null || amount.Amount <= 0)
            throw new BillerValidationException("Amount must be greater than zero.");

        var client = _httpClientFactory.CreateClient();
        
        var payload = new 
        { 
            PhoneNumber = customerReference, 
            Amount = amount.Amount, 
            PaymentReference = paymentId.ToString(),
            CallbackUrl = CallbackUrl
        };

        try
        {
            var response = await client.PostAsJsonAsync("/api/pay", payload, ct);

            if (response.StatusCode == HttpStatusCode.Accepted)
            {
                return new BillerPaymentResult(BillerPaymentOutcome.Unknown, FailureReason: "Awaiting callback.");
            }
            
            return new BillerPaymentResult(BillerPaymentOutcome.Failed, FailureReason: $"HTTP {(int)response.StatusCode}");
        }
        catch (TaskCanceledException)
        {
            return new BillerPaymentResult(BillerPaymentOutcome.Failed, FailureReason: "Request timed out.");
        }
        catch (Exception ex)
        {
            return new BillerPaymentResult(BillerPaymentOutcome.Failed, FailureReason: ex.Message);
        }
    }
}