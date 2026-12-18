using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PayLink.BillerIntegration.Configuration;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;


namespace PayLink.BillerIntegration.Infrastructure.Adapters;

public class ElectroCoAdapter : IBillerAdapter, IInquiryAdapter, ISettlementAdapter
{
    private const string SignatureHeader = "X-Signature";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _signingSecret;

    public ElectroCoAdapter(IHttpClientFactory httpClientFactory, IOptions<BillerSettings> settings)
    {
        _httpClientFactory = httpClientFactory;
        _signingSecret = settings.Value.ElectroCoSigningSecret;
    }

    public string BillerCode => "ELECTRO";

    public async Task<Money> InquireAsync(string customerReference, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(customerReference))
            throw new BillerValidationException("Customer reference cannot be empty.");

        var client = _httpClientFactory.CreateClient(BillerClientNames.ElectroCo);
        var path = $"/api/inquiry/{customerReference}";
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(SignatureHeader, ComputeSignature($"GET:{path}"));

        var response = await client.SendAsync(request, ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new BillerInquiryFailedException($"Meter number '{customerReference}' was not found at ElectroCo.");

        if (!response.IsSuccessStatusCode)
            throw new BillerServiceUnavailableException("ElectroCo");

        var json = await response.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);

        var amountPiasters = doc.RootElement.GetProperty("amount_piasters").GetInt64();
        return new Money(amountPiasters / 100m);
    }

    public async Task<BillerPaymentResult> PayAsync(Guid paymentId, string customerReference, Money amount, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(customerReference))
            throw new BillerValidationException("Customer reference cannot be empty.");

        if (amount is null || amount.Amount <= 0)
            throw new BillerValidationException("Amount must be greater than zero.");

        var client = _httpClientFactory.CreateClient(BillerClientNames.ElectroCo);
        var amountPiasters = (long)Math.Round(amount.Amount * 100m, 0, MidpointRounding.AwayFromZero);

        var payload = JsonSerializer.Serialize(new
        {
            meter_no = customerReference,
            amount_piasters = amountPiasters,
            reference = paymentId.ToString()
        });

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/pay")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.Add(SignatureHeader, ComputeSignature(payload));

        try
        {
            var response = await client.SendAsync(request, ct);

            if (response.IsSuccessStatusCode)
            {
                var json = await response.Content.ReadAsStringAsync(ct);

                try
                {
                    using var doc = JsonDocument.Parse(json);
                    var transactionId = doc.RootElement.GetProperty("transaction_id").GetString();
                    return new BillerPaymentResult(BillerPaymentOutcome.Completed, transactionId);
                }
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
                {
                    // The biller accepted the payment but we cannot read its answer: the money may
                    // already have moved, so this must never be finalized as Failed (which refunds).
                    return new BillerPaymentResult(
                        BillerPaymentOutcome.Unknown,
                        FailureReason: $"Unreadable success response from ElectroCo: {ex.Message}");
                }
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
        var path = $"/api/settlement/{dateString}";
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add(SignatureHeader, ComputeSignature($"GET:{path}"));

        var response = await client.SendAsync(request, ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new BillerSettlementFailedException($"Settlement file for {dateString} was not found at ElectroCo.");

        if (!response.IsSuccessStatusCode)
            throw new BillerServiceUnavailableException("ElectroCo");

        return await response.Content.ReadAsStringAsync(ct);
    }

    private string ComputeSignature(string payload)
    {
        var key = Encoding.UTF8.GetBytes(_signingSecret);
        var data = Encoding.UTF8.GetBytes(payload);
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, data));
    }
}
