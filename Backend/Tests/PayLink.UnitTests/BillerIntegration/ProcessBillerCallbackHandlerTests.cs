using Moq;
using PayLink.BillerIntegration.Application;
using PayLink.BillerIntegration.Domain.Exceptions;
using PayLink.Contracts.Billers;
using PayLink.Contracts.Payments;
using Xunit;

namespace PayLink.UnitTests.BillerIntegration;

public class ProcessBillerCallbackHandlerTests
{
    [Fact]
    public async Task Handle_WhenStatusIsSuccess_CallsPaymentCallbackWithCompleted()
    {
        // Arrange
        var paymentId = Guid.NewGuid();
        var mockCallbackService = new Mock<IPaymentCallbackService>();
        var handler = new ProcessBillerCallbackHandler(mockCallbackService.Object);

        var command = new ProcessBillerCallbackCommand(
            EventId: "evt-123",
            PaymentReference: paymentId.ToString(),
            ExternalReference: "TU-EXT-999",
            Status: "Success");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.True(result);
        mockCallbackService.Verify(
            x => x.HandleBillerCallbackAsync(
                paymentId,
                BillerPaymentOutcome.Completed,
                "TU-EXT-999",
                null,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WhenStatusIsFailed_CallsPaymentCallbackWithFailedAndReason()
    {
        // Arrange
        var paymentId = Guid.NewGuid();
        var mockCallbackService = new Mock<IPaymentCallbackService>();
        var handler = new ProcessBillerCallbackHandler(mockCallbackService.Object);

        var command = new ProcessBillerCallbackCommand(
            EventId: "evt-456",
            PaymentReference: paymentId.ToString(),
            ExternalReference: "TU-EXT-111",
            Status: "Failed",
            FailureReason: "Insufficient balance at operator");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.True(result);
        mockCallbackService.Verify(
            x => x.HandleBillerCallbackAsync(
                paymentId,
                BillerPaymentOutcome.Failed,
                "TU-EXT-111",
                "Insufficient balance at operator",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WhenStatusIsFailedAndNoReason_UsesDefaultFailureReason()
    {
        // Arrange
        var paymentId = Guid.NewGuid();
        var mockCallbackService = new Mock<IPaymentCallbackService>();
        var handler = new ProcessBillerCallbackHandler(mockCallbackService.Object);

        var command = new ProcessBillerCallbackCommand(
            EventId: "evt-789",
            PaymentReference: paymentId.ToString(),
            ExternalReference: null,
            Status: "Failed");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.True(result);
        mockCallbackService.Verify(
            x => x.HandleBillerCallbackAsync(
                paymentId,
                BillerPaymentOutcome.Failed,
                null,
                "Biller reported failure.",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("SUCCESS")]
    [InlineData("Success")]
    public async Task Handle_WhenStatusCasingDiffers_StillMapsToCompleted(string status)
    {
        // Arrange
        var paymentId = Guid.NewGuid();
        var mockCallbackService = new Mock<IPaymentCallbackService>();
        var handler = new ProcessBillerCallbackHandler(mockCallbackService.Object);

        var command = new ProcessBillerCallbackCommand(
            EventId: "evt-case",
            PaymentReference: paymentId.ToString(),
            ExternalReference: "TU-EXT-777",
            Status: status);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.True(result);
        mockCallbackService.Verify(
            x => x.HandleBillerCallbackAsync(
                paymentId,
                BillerPaymentOutcome.Completed,
                "TU-EXT-777",
                null,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Handle_WhenEventIdIsInvalid_ThrowsBillerValidationException(string? invalidEventId)
    {
        // Arrange
        var mockCallbackService = new Mock<IPaymentCallbackService>();
        var handler = new ProcessBillerCallbackHandler(mockCallbackService.Object);

        var command = new ProcessBillerCallbackCommand(
            EventId: invalidEventId!,
            PaymentReference: Guid.NewGuid().ToString(),
            ExternalReference: "TU-EXT-123",
            Status: "Success");

        // Act & Assert
        await Assert.ThrowsAsync<BillerValidationException>(
            () => handler.Handle(command, CancellationToken.None));

        mockCallbackService.Verify(
            x => x.HandleBillerCallbackAsync(
                It.IsAny<Guid>(),
                It.IsAny<BillerPaymentOutcome>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Handle_WhenPaymentReferenceIsInvalid_ThrowsBillerValidationException(string? invalidRef)
    {
        // Arrange
        var mockCallbackService = new Mock<IPaymentCallbackService>();
        var handler = new ProcessBillerCallbackHandler(mockCallbackService.Object);

        var command = new ProcessBillerCallbackCommand(
            EventId: "evt-bad-ref",
            PaymentReference: invalidRef!,
            ExternalReference: "TU-EXT-123",
            Status: "Success");

        // Act & Assert
        await Assert.ThrowsAsync<BillerValidationException>(
            () => handler.Handle(command, CancellationToken.None));
    }

    [Fact]
    public async Task Handle_WhenPaymentReferenceIsNotGuid_ThrowsBillerValidationException()
    {
        // Arrange
        var mockCallbackService = new Mock<IPaymentCallbackService>();
        var handler = new ProcessBillerCallbackHandler(mockCallbackService.Object);

        var command = new ProcessBillerCallbackCommand(
            EventId: "evt-non-guid",
            PaymentReference: "not-a-guid",
            ExternalReference: "TU-EXT-123",
            Status: "Success");

        // Act & Assert
        await Assert.ThrowsAsync<BillerValidationException>(
            () => handler.Handle(command, CancellationToken.None));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Pending")]
    [InlineData("UnknownStatus")]
    public async Task Handle_WhenStatusIsInvalid_ThrowsBillerValidationException(string? invalidStatus)
    {
        // Arrange
        var mockCallbackService = new Mock<IPaymentCallbackService>();
        var handler = new ProcessBillerCallbackHandler(mockCallbackService.Object);

        var command = new ProcessBillerCallbackCommand(
            EventId: "evt-bad-status",
            PaymentReference: Guid.NewGuid().ToString(),
            ExternalReference: "TU-EXT-123",
            Status: invalidStatus!);

        // Act & Assert
        await Assert.ThrowsAsync<BillerValidationException>(
            () => handler.Handle(command, CancellationToken.None));
    }

    [Fact]
    public void Command_IdempotencyKey_ShouldEqualEventId()
    {
        // Arrange
        var command = new ProcessBillerCallbackCommand(
            EventId: "evt-idem-1",
            PaymentReference: Guid.NewGuid().ToString(),
            ExternalReference: null,
            Status: "Success");

        // Act
        var key = command.IdempotencyKey;

        // Assert
        Assert.Equal("evt-idem-1", key);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("FAILED")]
    [InlineData("Failed")]
    [InlineData("fAiLeD")]
    public async Task Handle_WhenFailedStatusCasingDiffers_StillMapsToFailed(string status)
    {
        // Arrange
        var paymentId = Guid.NewGuid();
        var mockCallbackService = new Mock<IPaymentCallbackService>();
        var handler = new ProcessBillerCallbackHandler(mockCallbackService.Object);

        var command = new ProcessBillerCallbackCommand(
            EventId: "evt-failed-case",
            PaymentReference: paymentId.ToString(),
            ExternalReference: "TU-EXT-555",
            Status: status,
            FailureReason: "Operator error");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.True(result);
        mockCallbackService.Verify(
            x => x.HandleBillerCallbackAsync(
                paymentId,
                BillerPaymentOutcome.Failed,
                "TU-EXT-555",
                "Operator error",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WhenSuccessAndExternalReferenceIsNull_StillCompletes()
    {
        // Arrange
        var paymentId = Guid.NewGuid();
        var mockCallbackService = new Mock<IPaymentCallbackService>();
        var handler = new ProcessBillerCallbackHandler(mockCallbackService.Object);

        var command = new ProcessBillerCallbackCommand(
            EventId: "evt-success-no-ext",
            PaymentReference: paymentId.ToString(),
            ExternalReference: null,
            Status: "Success");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.True(result);
        mockCallbackService.Verify(
            x => x.HandleBillerCallbackAsync(
                paymentId,
                BillerPaymentOutcome.Completed,
                null,
                null,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData(" Success ", BillerPaymentOutcome.Completed)]
    [InlineData("  FAILED  ", BillerPaymentOutcome.Failed)]
    [InlineData(" success", BillerPaymentOutcome.Completed)]
    [InlineData("failed   ", BillerPaymentOutcome.Failed)]
    public async Task Handle_WhenStatusHasSurroundingWhitespace_StillMapsCorrectly(string status, BillerPaymentOutcome expectedOutcome)
    {
        // Arrange
        var paymentId = Guid.NewGuid();
        var mockCallbackService = new Mock<IPaymentCallbackService>();
        var handler = new ProcessBillerCallbackHandler(mockCallbackService.Object);

        var command = new ProcessBillerCallbackCommand(
            EventId: "evt-ws",
            PaymentReference: paymentId.ToString(),
            ExternalReference: "TU-EXT-333",
            Status: status,
            FailureReason: expectedOutcome == BillerPaymentOutcome.Failed ? "Declined" : null);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.True(result);
        mockCallbackService.Verify(
            x => x.HandleBillerCallbackAsync(
                paymentId,
                expectedOutcome,
                "TU-EXT-333",
                expectedOutcome == BillerPaymentOutcome.Failed ? "Declined" : null,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}