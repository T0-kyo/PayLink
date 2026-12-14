using System.Net;
using Moq;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.BillerIntegration.Infrastructure.Adapters;
using PayLink.Contracts.Billers;
using PayLink.Shared.ValueObjects;
using RichardSzalay.MockHttp;


namespace PayLink.UnitTests.BillerIntegration;

public class ElectroCoAdapterTests
{
    [Fact]
    public async Task InquireAsync_WhenApiReturnsValidJson_ReturnsBillAmount()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://localhost:5001/api/inquiry/METER-123")
                .Respond("application/json", "{ \"billAmount\": 350.00 }");
        var adapter = CreateAdapter(mockHttp);


        // Act
        var result = await adapter.InquireAsync("METER-123");


        // Assert
        Assert.Equal(new Money(350.00m), result);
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
    public async Task PayAsync_WhenBillerReturnsSuccess_ReturnsCompletedResult()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Post, "http://localhost:5001/api/pay")
                .Respond("application/json", "{ \"status\": \"Paid\", \"transactionId\": \"EXT-12345\" }");
        var adapter = CreateAdapter(mockHttp);


        // Act
        var result = await adapter.PayAsync(Guid.NewGuid(), "METER-123", new Money(350.00m));


        // Assert
        Assert.Equal(BillerPaymentOutcome.Completed, result.Outcome);
        Assert.Equal("EXT-12345", result.ExternalReference);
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
    public async Task GetSettlementFileAsync_WhenCalled_ReturnsCsvString()
    {
        // Arrange
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When("http://localhost:5001/api/settlement/2026-12-12")
                .Respond("text/csv", "Reference,MeterNumber,Amount,Status\nEXT-1111,12345,350.00,Paid");
        var adapter = CreateAdapter(mockHttp);


        // Act
        var result = await adapter.GetSettlementFileAsync(new DateTime(2026, 12, 12));


        // Assert
        Assert.Contains("EXT-1111", result);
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

    private ElectroCoAdapter CreateAdapter(MockHttpMessageHandler mockHttp)
    {
        var client = mockHttp.ToHttpClient();
        client.BaseAddress = new Uri("http://localhost:5001");

        var mockHttpClientFactory = new Mock<IHttpClientFactory>();
        mockHttpClientFactory.Setup(x => x.CreateClient(It.IsAny<string>())).Returns(client);

        return new ElectroCoAdapter(mockHttpClientFactory.Object);
    }
}