using System.Net;
using Moq;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.BillerIntegration.Infrastructure.Adapters;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;
using RichardSzalay.MockHttp;


namespace PayLink.UnitTests.BillerIntegration;

public class AquaCoAdapterTests
{
    [Fact]
    public async Task InquireAsync_WhenApiReturnsValidXml_ReturnsBillAmount()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5002/api/inquiry")
                .Respond("text/xml", "<InquiryResponse><BillAmount>150.00</BillAmount></InquiryResponse>");
        var adapter = CreateAdapter(mockHttp);


        // Act
        var result = await adapter.InquireAsync("METER-123");


        // Assert
        Assert.Equal(new Money(150.00m), result);
    }

    [Fact]
    public async Task InquireAsync_WhenApiReturns404_ThrowsBillerInquiryFailedException()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5002/api/inquiry")
                .Respond(HttpStatusCode.NotFound);
        var adapter = CreateAdapter(mockHttp);


        // Act
        var task = adapter.InquireAsync("METER-123");


        // Assert
        await Assert.ThrowsAsync<BillerInquiryFailedException>(() => task);
    }

    [Fact]
    public async Task InquireAsync_WhenServerIsDown_ThrowsBillerServiceUnavailableException()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5002/api/inquiry")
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
    public async Task PayAsync_WhenBillerReturnsSuccess_ReturnsCompletedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5002/api/pay")
                .Respond("text/xml", "<PaymentResponse><Status>Success</Status><ExternalReference>AQUA-999</ExternalReference></PaymentResponse>");
        var adapter = CreateAdapter(mockHttp);


        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(150.00m));


        // Assert
        Assert.Equal(BillerPaymentOutcome.Completed, result.Outcome);
        Assert.Equal("AQUA-999", result.ExternalReference);
    }

    [Fact]
    public async Task PayAsync_WhenBillerRejectsPayment_ReturnsFailedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5002/api/pay")
                .Respond("text/xml", "<PaymentResponse><Status>Failed</Status><ErrorCode>AQUA_99</ErrorCode><Message>Payment exceeds bill amount.</Message></PaymentResponse>");
        var adapter = CreateAdapter(mockHttp);


        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(200.00m));


        // Assert
        Assert.Equal(BillerPaymentOutcome.Failed, result.Outcome);
        Assert.Contains("Payment exceeds bill amount.", result.FailureReason);
    }

    [Fact]
    public async Task PayAsync_WhenBillerReturns404_ReturnsFailedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5002/api/pay")
                .Respond(HttpStatusCode.NotFound);
        var adapter = CreateAdapter(mockHttp);


        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(150.00m));


        // Assert
        Assert.Equal(BillerPaymentOutcome.Failed, result.Outcome);
        Assert.Contains("404", result.FailureReason);
    }

    [Fact]
    public async Task PayAsync_WhenServerIsDown_ReturnsFailedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5002/api/pay")
                .Respond(HttpStatusCode.InternalServerError);
        var adapter = CreateAdapter(mockHttp);


        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(150.00m));


        // Assert
        Assert.Equal(BillerPaymentOutcome.Failed, result.Outcome);
        Assert.Contains("500", result.FailureReason);
    }

    [Fact]
    public async Task PayAsync_WhenTimeoutOccurs_ReturnsUnknownResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5002/api/pay")
                .Respond(async () =>
                {
                    await Task.Delay(12000);
                    return new HttpResponseMessage(HttpStatusCode.OK);
                });
        var adapter = CreateAdapter(mockHttp);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(150.00m), cts.Token);

        // Assert
        Assert.Equal(BillerPaymentOutcome.Unknown, result.Outcome);
        Assert.Contains("timed out", result.FailureReason, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(null, 150.00)]
    [InlineData("", 150.00)]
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
    public async Task PayAsync_WhenSuccessBodyIsNotValidXml_ReturnsUnknownResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5002/api/pay")
                .Respond("text/xml", "<PaymentResponse><Status>Success");
        var adapter = CreateAdapter(mockHttp);


        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(150.00m));


        // Assert: an unreadable success must not be Failed (that refunds) and must not throw (that
        // leaves the hold with no payment row to reconcile).
        Assert.Equal(BillerPaymentOutcome.Unknown, result.Outcome);
        Assert.Contains("Unreadable success response", result.FailureReason);
    }

    [Fact]
    public async Task PayAsync_WhenSuccessBodyHasNoStatus_ReturnsUnknownResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5002/api/pay")
                .Respond("text/xml", "<PaymentResponse><SomethingElse>1</SomethingElse></PaymentResponse>");
        var adapter = CreateAdapter(mockHttp);


        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(150.00m));


        // Assert
        Assert.Equal(BillerPaymentOutcome.Unknown, result.Outcome);
        Assert.Contains("Unreadable success response", result.FailureReason);
    }

    private AquaCoAdapter CreateAdapter(MockHttpMessageHandler mockHttp)
    {
        var client = mockHttp.ToHttpClient();
        client.BaseAddress = new Uri("http://localhost:5002");

        var mockHttpClientFactory = new Mock<IHttpClientFactory>();
        mockHttpClientFactory.Setup(x => x.CreateClient(It.IsAny<string>())).Returns(client);

        return new AquaCoAdapter(mockHttpClientFactory.Object);
    }
}