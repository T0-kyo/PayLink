using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Moq;
using PayLink.BillerIntegration.Configuration;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.BillerIntegration.Infrastructure.Adapters;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;
using RichardSzalay.MockHttp;


namespace PayLink.UnitTests.BillerIntegration;

public class ElectroCoAdapterTests
{
    private const string TestSigningSecret = "test-electroco-v2-secret-key-32b";

    [Fact]
    public async Task InquireAsync_WhenApiReturnsV2PiastersJson_SignsRequestAndReturnsMoneyInPounds()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        string? capturedSignature = null;
        mockHttp.When(HttpMethod.Get, "http://localhost:5001/api/inquiry/METER-123")
                .Respond(req =>
                {
                    capturedSignature = req.Headers.TryGetValues("X-Signature", out var values)
                        ? values.SingleOrDefault()
                        : null;

                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            "{ \"meter_no\": \"METER-123\", \"amount_piasters\": 35050 }",
                            Encoding.UTF8,
                            "application/json")
                    };
                });
        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.InquireAsync("METER-123");

        // Assert
        Assert.Equal(new Money(350.50m), result);
        Assert.Equal(ComputeSignature("GET:/api/inquiry/METER-123"), capturedSignature);
    }

    [Fact]
    public async Task InquireAsync_WhenApiReturns404_ThrowsBillerInquiryFailedException()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://localhost:5001/api/inquiry/INVALID")
                .Respond(HttpStatusCode.NotFound);
        var adapter = CreateAdapter(mockHttp);

        // Act
        var task = adapter.InquireAsync("INVALID");

        // Assert
        await Assert.ThrowsAsync<BillerInquiryFailedException>(() => task);
    }

    [Fact]
    public async Task InquireAsync_WhenServerIsDown_ThrowsBillerServiceUnavailableException()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://localhost:5001/api/inquiry/METER-123")
                .Respond(HttpStatusCode.InternalServerError);
        var adapter = CreateAdapter(mockHttp);

        // Act
        var task = adapter.InquireAsync("METER-123");

        // Assert
        await Assert.ThrowsAsync<BillerServiceUnavailableException>(() => task);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task InquireAsync_WhenCustomerReferenceIsInvalid_ThrowsBillerValidationException(string? invalidRef)
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        var adapter = CreateAdapter(mockHttp);

        // Act
        var task = adapter.InquireAsync(invalidRef!);

        // Assert
        await Assert.ThrowsAsync<BillerValidationException>(() => task);
    }

    [Fact]
    public async Task PayAsync_WhenCalled_SendsV2MeterNoIntegerPiastersAndXSignature()
    {
        // Arrange
        var paymentId = Guid.NewGuid();
        var mockHttp = new MockHttpMessageHandler();
        string? capturedBody = null;
        string? capturedSignature = null;

        mockHttp.When(HttpMethod.Post, "http://localhost:5001/api/pay")
                .Respond(async req =>
                {
                    capturedBody = await req.Content!.ReadAsStringAsync();
                    capturedSignature = req.Headers.TryGetValues("X-Signature", out var values)
                        ? values.SingleOrDefault()
                        : null;

                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            "{ \"status\": \"Paid\", \"transaction_id\": \"EXT-12345\" }",
                            Encoding.UTF8,
                            "application/json")
                    };
                });
        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.PayAsync(paymentId, "METER-123", new Money(350.25m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Completed, result.Outcome);
        Assert.Equal("EXT-12345", result.ExternalReference);
        Assert.NotNull(capturedBody);
        Assert.Equal(ComputeSignature(capturedBody!), capturedSignature);

        using var doc = JsonDocument.Parse(capturedBody!);
        Assert.Equal("METER-123", doc.RootElement.GetProperty("meter_no").GetString());
        Assert.Equal(35025L, doc.RootElement.GetProperty("amount_piasters").GetInt64());
        Assert.Equal(paymentId.ToString(), doc.RootElement.GetProperty("reference").GetString());
    }

    [Fact]
    public async Task PayAsync_WhenBillerReturnsServerError_ReturnsFailedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5001/api/pay")
                .Respond(HttpStatusCode.InternalServerError);
        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(350.00m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Failed, result.Outcome);
        Assert.Contains("500", result.FailureReason);
    }

    [Fact]
    public async Task PayAsync_WhenBillerReturns404_ReturnsFailedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5001/api/pay")
                .Respond(HttpStatusCode.NotFound);
        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(350.00m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Failed, result.Outcome);
        Assert.Contains("404", result.FailureReason);
    }

    // (Hard Case #2)
    [Fact]
    public async Task PayAsync_WhenTimeoutOccurs_ReturnsUnknownResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5001/api/pay")
                .Respond(async () =>
                {
                    await Task.Delay(12000);
                    return new HttpResponseMessage(HttpStatusCode.OK);
                });
        var adapter = CreateAdapter(mockHttp);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(350.00m), cts.Token);

        // Assert
        Assert.Equal(BillerPaymentOutcome.Unknown, result.Outcome);
    }

    [Theory]
    [InlineData(null, 350.00)]
    [InlineData("", 350.00)]
    [InlineData("METER-123", 0)]
    public async Task PayAsync_WhenInputsAreInvalid_ThrowsBillerValidationException(string? invalidRef, decimal invalidAmount)
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        var adapter = CreateAdapter(mockHttp);

        // Act
        var task = adapter.PayAsync(Guid.NewGuid(), invalidRef!, new Money(invalidAmount));

        // Assert
        await Assert.ThrowsAsync<BillerValidationException>(() => task);
    }

    [Fact]
    public async Task GetSettlementFileAsync_WhenCalled_SignsRequestAndReturnsCsvString()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        string? capturedSignature = null;
        mockHttp.When("http://localhost:5001/api/settlement/2026-12-12")
                .Respond(req =>
                {
                    capturedSignature = req.Headers.TryGetValues("X-Signature", out var values)
                        ? values.SingleOrDefault()
                        : null;

                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            "Reference,MeterNumber,Amount,Status\nEXT-1111,12345,350.00,Paid",
                            Encoding.UTF8,
                            "text/csv")
                    };
                });
        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.GetSettlementFileAsync(new DateTime(2026, 12, 12));

        // Assert
        Assert.Contains("EXT-1111", result);
        Assert.Equal(ComputeSignature("GET:/api/settlement/2026-12-12"), capturedSignature);
    }

    [Fact]
    public async Task GetSettlementFileAsync_WhenApiReturns404_ThrowsBillerSettlementFailedException()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://localhost:5001/api/settlement/2026-12-12")
                .Respond(HttpStatusCode.NotFound);
        var adapter = CreateAdapter(mockHttp);

        // Act
        var task = adapter.GetSettlementFileAsync(new DateTime(2026, 12, 12));

        // Assert
        await Assert.ThrowsAsync<BillerSettlementFailedException>(() => task);
    }

    [Fact]
    public async Task GetSettlementFileAsync_WhenServerIsDown_ThrowsBillerServiceUnavailableException()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://localhost:5001/api/settlement/2026-12-12")
                .Respond(HttpStatusCode.InternalServerError);
        var adapter = CreateAdapter(mockHttp);

        // Act
        var task = adapter.GetSettlementFileAsync(new DateTime(2026, 12, 12));

        // Assert
        await Assert.ThrowsAsync<BillerServiceUnavailableException>(() => task);
    }

    [Fact]
    public async Task PayAsync_WhenSuccessBodyHasNoTransactionId_ReturnsUnknownResult()
    {
        // Arrange: the biller accepted the payment but the body is unreadable.
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5001/api/pay")
                .Respond("application/json", "{ \"status\": \"ok\" }");
        var adapter = CreateAdapter(mockHttp);


        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(350.00m));


        // Assert: never Failed - the money may already have moved.
        Assert.Equal(BillerPaymentOutcome.Unknown, result.Outcome);
        Assert.Contains("Unreadable success response", result.FailureReason);
    }

    private static string ComputeSignature(string payload)
    {
        var key = Encoding.UTF8.GetBytes(TestSigningSecret);
        var data = Encoding.UTF8.GetBytes(payload);
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, data));
    }

    private ElectroCoAdapter CreateAdapter(MockHttpMessageHandler mockHttp)
    {
        var client = mockHttp.ToHttpClient();
        client.BaseAddress = new Uri("http://localhost:5001");

        var mockHttpClientFactory = new Mock<IHttpClientFactory>();
        mockHttpClientFactory.Setup(x => x.CreateClient(It.IsAny<string>())).Returns(client);

        var settings = Options.Create(new BillerSettings
        {
            ElectroCoSigningSecret = TestSigningSecret
        });

        return new ElectroCoAdapter(mockHttpClientFactory.Object, settings);
    }
}
