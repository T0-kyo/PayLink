using System.Net;
using System.Text;
using PayLink.BillerIntegration.Configuration;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerIntegration.Infrastructure.Adapters;

public class NetCoAdapter : IBillerAdapter, ISettlementAdapter
{
    private readonly IHttpClientFactory _httpClientFactory;

    public NetCoAdapter(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public string BillerCode => "NETCO";

    public async Task<BillerPaymentResult> PayAsync(Guid paymentId, string customerReference, Money amount, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(customerReference))
            throw new BillerValidationException("Customer reference cannot be empty.");

        if (amount is null || amount.Amount <= 0)
            throw new BillerValidationException("Amount must be greater than zero.");

        var client = _httpClientFactory.CreateClient(BillerClientNames.NetCo);

        var csvContent = "Reference,AccountNumber,Amount\n" +
                         $"{paymentId},{customerReference},{amount.Amount}";

        var content = new StringContent(csvContent, Encoding.UTF8, "text/csv");

        try
        {
            var response = await client.PostAsync("/api/batch/upload", content, ct);

            if (response.IsSuccessStatusCode)
            {
                return new BillerPaymentResult(BillerPaymentOutcome.Completed);
            }

            return new BillerPaymentResult(BillerPaymentOutcome.Failed, FailureReason: $"HTTP {(int)response.StatusCode}");
        }
        catch (TaskCanceledException)
        {
            // A batch upload that timed out may still have been received - never refund on it.
            return new BillerPaymentResult(BillerPaymentOutcome.Unknown, FailureReason: "Request timed out.");
        }
        catch (Exception ex)
        {
            return new BillerPaymentResult(BillerPaymentOutcome.Failed, FailureReason: ex.Message);
        }
    }

    public async Task<string> GetSettlementFileAsync(DateTime date, CancellationToken ct = default)
    {
        var client = _httpClientFactory.CreateClient(BillerClientNames.NetCo);
        var dateString = date.ToString("yyyy-MM-dd");

        var response = await client.GetAsync($"/api/batch/result/{dateString}", ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new BillerSettlementFailedException($"Settlement file for {dateString} was not found at NetCo.");

        if (!response.IsSuccessStatusCode)
            throw new BillerServiceUnavailableException("NetCo");

        return await response.Content.ReadAsStringAsync(ct);
    }
}