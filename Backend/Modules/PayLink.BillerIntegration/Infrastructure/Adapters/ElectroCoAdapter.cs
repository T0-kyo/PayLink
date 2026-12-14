using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PayLink.BillerIntegration.Configuration;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerIntegration.Infrastructure.Adapters;

public class ElectroCoAdapter : IBillerAdapter, IInquiryAdapter, ISettlementAdapter
{
    private readonly IHttpClientFactory _httpClientFactory;

    public ElectroCoAdapter(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public string BillerCode => "ELECTRO";

    public async Task<Money> InquireAsync(string customerReference, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(customerReference))
            throw new BillerValidationException("Customer reference cannot be empty.");

        var client = _httpClientFactory.CreateClient(BillerClientNames.ElectroCo);
        var response = await client.GetAsync($"/api/inquiry/{customerReference}", ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new BillerInquiryFailedException($"Meter number '{customerReference}' was not found at ElectroCo.");

        if (!response.IsSuccessStatusCode)
            throw new BillerServiceUnavailableException("ElectroCo");

        var json = await response.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);

        return new Money(doc.RootElement.GetProperty("billAmount").GetDecimal());
    }

    public async Task<BillerPaymentResult> PayAsync(Guid paymentId, string customerReference, Money amount, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(customerReference))
            throw new BillerValidationException("Customer reference cannot be empty.");

        if (amount is null || amount.Amount <= 0)
            throw new BillerValidationException("Amount must be greater than zero.");

        var client = _httpClientFactory.CreateClient(BillerClientNames.ElectroCo);
        var payload = new { MeterNumber = customerReference, Amount = amount.Amount, Reference = paymentId.ToString() };

        try
        {
            var response = await client.PostAsJsonAsync($"/api/pay", payload, ct);

            if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(json);

                var transactionId = doc.RootElement.GetProperty("transactionId").GetString();
                return new BillerPaymentResult(BillerPaymentOutcome.Completed, transactionId);
            }

            return new BillerPaymentResult(BillerPaymentOutcome.Failed, FailureReason: $"HTTP {(int)response.StatusCode}");
        }
        catch (TaskCanceledException)
        {
            return new BillerPaymentResult(BillerPaymentOutcome.Unknown, FailureReason: "Request timed out.");
        }
        catch (Exception ex)
        {
            return new BillerPaymentResult(BillerPaymentOutcome.Failed, FailureReason: ex.Message);
        }
    }

    public async Task<string> GetSettlementFileAsync(DateTime date, CancellationToken ct = default)
    {
        var client = _httpClientFactory.CreateClient(BillerClientNames.ElectroCo);
        var dateString = date.ToString("yyyy-MM-dd");
        var response = await client.GetAsync($"/api/settlement/{dateString}", ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new BillerSettlementFailedException($"Settlement file for {dateString} was not found at ElectroCo.");

        if (!response.IsSuccessStatusCode)
            throw new BillerServiceUnavailableException("ElectroCo");

        return await response.Content.ReadAsStringAsync(ct);
    }
}