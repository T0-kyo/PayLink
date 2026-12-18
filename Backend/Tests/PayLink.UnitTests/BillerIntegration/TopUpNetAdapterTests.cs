using System.Net;
using Moq;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.BillerIntegration.Infrastructure.Adapters;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;
using RichardSzalay.MockHttp;
using Microsoft.Extensions.Options;
using PayLink.BillerIntegration.Configuration;


namespace PayLink.UnitTests.BillerIntegration;

public class TopUpNetAdapterTests
{
    [Fact]
    public async Task PayAsync_WhenBillerReturnsAccepted_ReturnsUnknownResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5003/api/pay")
                .Respond(HttpStatusCode.Accepted);

        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "01012345678", new Money(50.00m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Unknown, result.Outcome);
    }

    [Fact]
    public async Task PayAsync_WhenBillerReturnsBadRequest_ReturnsFailedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5003/api/pay")
                .Respond(HttpStatusCode.BadRequest);

        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "INVALID-PHONE", new Money(50.00m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Failed, result.Outcome);
        Assert.Contains("400", result.FailureReason);
    }

    [Fact]
    public async Task PayAsync_WhenBillerReturns404_ReturnsFailedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5003/api/pay")
                .Respond(HttpStatusCode.NotFound);

        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "01012345678", new Money(50.00m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Failed, result.Outcome);
        Assert.Contains("404", result.FailureReason);
    }

    [Fact]
    public async Task PayAsync_WhenServerIsDown_ReturnsFailedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5003/api/pay")
                .Respond(HttpStatusCode.InternalServerError);

        var adapter = CreateAdapter(mockHttp);

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "01012345678", new Money(50.00m));

        // Assert
        Assert.Equal(BillerPaymentOutcome.Failed, result.Outcome);
        Assert.Contains("500", result.FailureReason);
    }

    [Fact]
    public async Task PayAsync_WhenTimeoutOccurs_ReturnsUnknownResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5003/api/pay")
                .Respond(async () =>
                {
                    await Task.Delay(12000);
                    return new HttpResponseMessage(HttpStatusCode.Accepted);
                });

        var adapter = CreateAdapter(mockHttp);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "01012345678", new Money(50.00m), cts.Token);

        // Assert
        Assert.Equal(BillerPaymentOutcome.Unknown, result.Outcome);
        Assert.Contains("timed out", result.FailureReason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(null, 50.00)]
    [InlineData("", 50.00)]
    [InlineData("01012345678", 0)]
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

    private TopUpNetAdapter CreateAdapter(MockHttpMessageHandler mockHttp)
    {
        var client = mockHttp.ToHttpClient();
        client.BaseAddress = new Uri("http://localhost:5003");

        var mockHttpClientFactory = new Mock<IHttpClientFactory>();
        mockHttpClientFactory.Setup(x => x.CreateClient(It.IsAny<string>())).Returns(client);

        return new TopUpNetAdapter(mockHttpClientFactory.Object, Options.Create(new BillerSettings { CallbackUrl = "http://test-callback" }));
    }
}