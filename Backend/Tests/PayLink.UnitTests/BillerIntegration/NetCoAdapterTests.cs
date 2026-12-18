using System.Net;
using Moq;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.BillerIntegration.Infrastructure.Adapters;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;
using RichardSzalay.MockHttp;


namespace PayLink.UnitTests.BillerIntegration;

public class NetCoAdapterTests
{
    private const string BaseUrl = "http://localhost:5004";

    [Fact]
    public async Task PayAsync_WhenCsvUploadSucceeds_ReturnsCompletedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, $"{BaseUrl}/api/batch/upload")
                .Respond(HttpStatusCode.OK);

        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "ACC-123", new Money(100.00m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Completed, result.Outcome);
    }

    [Fact]
    public async Task PayAsync_WhenBillerReturnsBadRequest_ReturnsFailedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, $"{BaseUrl}/api/batch/upload")
                .Respond(HttpStatusCode.BadRequest);

        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "ACC-123", new Money(100.00m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Failed, result.Outcome);
        Assert.Contains("400", result.FailureReason);
    }

    [Fact]
    public async Task PayAsync_WhenBillerReturns404_ReturnsFailedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, $"{BaseUrl}/api/batch/upload")
                .Respond(HttpStatusCode.NotFound);

        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "ACC-123", new Money(100.00m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Failed, result.Outcome);
        Assert.Contains("404", result.FailureReason);
    }

    [Fact]
    public async Task PayAsync_WhenServerIsDown_ReturnsFailedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, $"{BaseUrl}/api/batch/upload")
                .Respond(HttpStatusCode.InternalServerError);

        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "ACC-123", new Money(100.00m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Failed, result.Outcome);
        Assert.Contains("500", result.FailureReason);
    }

    [Fact]
    public async Task PayAsync_WhenTimeoutOccurs_ReturnsUnknownResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, $"{BaseUrl}/api/batch/upload")
                .Respond(async () =>
                {
                    await Task.Delay(12000);
                    return new HttpResponseMessage(HttpStatusCode.OK);
                });

        var adapter = CreateAdapter(mockHttp);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "ACC-123", new Money(100.00m), cts.Token);

        // Assert
        // A timed-out batch upload may still have been received, so it must not be finalized as
        // Failed (which refunds); the other three adapters map a timeout to Unknown as well.
        Assert.Equal(BillerPaymentOutcome.Unknown, result.Outcome);
        Assert.Contains("timed out", result.FailureReason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(null, 100.00)]
    [InlineData("", 100.00)]
    [InlineData("ACC-123", 0)]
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
    public async Task GetSettlementFileAsync_WhenCalled_ReturnsCsvString()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Get, $"{BaseUrl}/api/batch/result/2026-12-12")
                .Respond("text/csv", "Reference,Status\nNET-1111,Success");

        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.GetSettlementFileAsync(new DateTime(2026, 12, 12));

        // Assert
        Assert.Contains("NET-1111", result);
    }

    [Fact]
    public async Task GetSettlementFileAsync_WhenApiReturns404_ThrowsBillerSettlementFailedException()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Get, $"{BaseUrl}/api/batch/result/2026-12-12")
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
        mockHttp.When(HttpMethod.Get, $"{BaseUrl}/api/batch/result/2026-12-12")
                .Respond(HttpStatusCode.InternalServerError);

        var adapter = CreateAdapter(mockHttp);

        // Act
        var task = adapter.GetSettlementFileAsync(new DateTime(2026, 12, 12));

        // Assert
        await Assert.ThrowsAsync<BillerServiceUnavailableException>(() => task);
    }

    private NetCoAdapter CreateAdapter(MockHttpMessageHandler mockHttp)
    {
        var client = mockHttp.ToHttpClient();
        client.BaseAddress = new Uri(BaseUrl);

        var mockHttpClientFactory = new Mock<IHttpClientFactory>();
        mockHttpClientFactory.Setup(x => x.CreateClient(It.IsAny<string>())).Returns(client);

        return new NetCoAdapter(mockHttpClientFactory.Object);
    }
}