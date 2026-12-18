using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Host.Behaviors;
using PayLink.Host.Configuration;
using PayLink.Host.Persistence;
using PayLink.PaymentProcessing.Application;
using PayLink.Shared.Exceptions;

namespace PayLink.Tests.PaymentProcessing;

public class IdempotencyBehaviorTests
{
    private static PayLinkDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PayLinkDbContext>()
            .UseInMemoryDatabase($"paylink-idempotency-{Guid.NewGuid()}")
            .Options;

        return new PayLinkDbContext(options);
    }

    private static IdempotencyBehavior<ProcessPaymentCommand, ProcessPaymentResult> CreateBehavior(
        PayLinkDbContext db,
        int staleMinutes = 5)
    {
        return new IdempotencyBehavior<ProcessPaymentCommand, ProcessPaymentResult>(
            db,
            Options.Create(new IdempotencySettings { StaleProcessingMinutes = staleMinutes }));
    }

    private static ProcessPaymentCommand CreateCommand(string key = "idem-1", decimal amount = 350m) =>
        new(
            IdempotencyKey: key,
            AccountId: Guid.Parse("11111111-1111-1111-1111-111111111111"),
            BillerCode: "ELECTRO",
            CustomerReference: "METER-001",
            Amount: amount);

    [Fact]
    public async Task Handle_RepeatedRequest_ReturnsOriginalDtoWithoutCallingHandlerTwice()
    {
        await using var db = CreateDbContext();
        var behavior = CreateBehavior(db);
        var command = CreateCommand();
        var calls = 0;

        var expected = new ProcessPaymentResult(
            Guid.NewGuid(),
            command.AccountId,
            command.BillerCode,
            command.Amount.Amount,
            "Completed",
            null);

        var first = await behavior.Handle(
            command,
            _ =>
            {
                calls++;
                return Task.FromResult(expected);
            },
            CancellationToken.None);

        var second = await behavior.Handle(
            command,
            _ =>
            {
                calls++;
                throw new InvalidOperationException("Handler must not be invoked on replay.");
            },
            CancellationToken.None);

        Assert.Equal(1, calls);
        Assert.Equal(expected, first);
        Assert.Equal(expected, second);

        var stored = await db.IdempotencyRecords.SingleAsync(x => x.Key == command.IdempotencyKey);
        Assert.Equal(IdempotencyStatus.Completed, stored.Status);

        using var doc = JsonDocument.Parse(stored.ResponseBody!);
        var names = doc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToList();
        Assert.Equal(["AccountId", "Amount", "BillerCode", "FailureReason", "Id", "Status"], names);
    }

    [Fact]
    public async Task Handle_CompletedKeyReusedWithDifferentPayload_ThrowsPayloadMismatchAndKeepsRecord()
    {
        await using var db = CreateDbContext();
        var behavior = CreateBehavior(db);
        var firstCommand = CreateCommand(key: "idem-mismatch", amount: 350m);
        var differentCommand = CreateCommand(key: "idem-mismatch", amount: 500m);

        var expected = new ProcessPaymentResult(
            Guid.NewGuid(),
            firstCommand.AccountId,
            firstCommand.BillerCode,
            firstCommand.Amount.Amount,
            "Completed",
            null);

        await behavior.Handle(firstCommand, _ => Task.FromResult(expected), CancellationToken.None);

        var calls = 0;
        var ex = await Assert.ThrowsAsync<PayloadMismatchException>(() =>
            behavior.Handle(
                differentCommand,
                _ =>
                {
                    calls++;
                    return Task.FromResult(expected);
                },
                CancellationToken.None));

        // Decisions log #9: a modified payload on a reused key is 409 Conflict, not 422.
        Assert.Equal(System.Net.HttpStatusCode.Conflict, ex.StatusCode);

        Assert.Equal(0, calls);
        var stored = await db.IdempotencyRecords.SingleAsync(x => x.Key == "idem-mismatch");
        Assert.Equal(IdempotencyStatus.Completed, stored.Status);
    }

    [Fact]
    public async Task Handle_BusinessFailureBeforeCompletion_RemovesOwnedStartedRecordAndAllowsRetry()
    {
        await using var db = CreateDbContext();
        var behavior = CreateBehavior(db);
        var command = CreateCommand(key: "idem-biz-fail");

        await Assert.ThrowsAsync<DomainException>(() =>
            behavior.Handle(
                command,
                _ => throw new DomainException("Biller 'ELECTRO' is currently disabled."),
                CancellationToken.None));

        Assert.Empty(await db.IdempotencyRecords.ToListAsync());

        var expected = new ProcessPaymentResult(
            Guid.NewGuid(),
            command.AccountId,
            command.BillerCode,
            command.Amount.Amount,
            "Completed",
            null);

        var retryResult = await behavior.Handle(command, _ => Task.FromResult(expected), CancellationToken.None);

        Assert.Equal(expected, retryResult);
        var stored = await db.IdempotencyRecords.SingleAsync(x => x.Key == command.IdempotencyKey);
        Assert.Equal(IdempotencyStatus.Completed, stored.Status);
    }

    [Fact]
    public async Task Handle_InFlightStartedRecordOwnedByAnotherRequest_ThrowsConflictAndDoesNotDeleteIt()
    {
        await using var db = CreateDbContext();
        var command = CreateCommand(key: "idem-inflight");
        var bodyHash = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(command))));

        var otherRecord = new IdempotencyRecord
        {
            Key = command.IdempotencyKey,
            BodyHash = bodyHash,
            Status = IdempotencyStatus.Started,
            CreatedAt = DateTime.UtcNow
        };
        db.IdempotencyRecords.Add(otherRecord);
        await db.SaveChangesAsync();

        var behavior = CreateBehavior(db, staleMinutes: 5);

        await Assert.ThrowsAsync<ConflictException>(() =>
            behavior.Handle(
                command,
                _ => throw new DomainException("Should not run."),
                CancellationToken.None));

        var remaining = await db.IdempotencyRecords.SingleAsync(x => x.Key == command.IdempotencyKey);
        Assert.Equal(otherRecord.Id, remaining.Id);
        Assert.Equal(IdempotencyStatus.Started, remaining.Status);
    }

    [Fact]
    public async Task Handle_UnexpectedException_RemovesOwnedStartedRecordAndAllowsRetry()
    {
        await using var db = CreateDbContext();
        var behavior = CreateBehavior(db);
        var command = CreateCommand(key: "idem-unexpected");

        await Assert.ThrowsAsync<TimeoutException>(() =>
            behavior.Handle(
                command,
                _ => throw new TimeoutException("Network dropped after biller call."),
                CancellationToken.None));

        // A transient failure must not lock the key out for StaleProcessingMinutes (5) of 409s.
        Assert.Empty(await db.IdempotencyRecords.ToListAsync());

        var expected = new ProcessPaymentResult(
            Guid.NewGuid(),
            command.AccountId,
            command.BillerCode,
            command.Amount.Amount,
            "Completed",
            null);

        var retryResult = await behavior.Handle(command, _ => Task.FromResult(expected), CancellationToken.None);

        Assert.Equal(expected, retryResult);
        var stored = await db.IdempotencyRecords.SingleAsync(x => x.Key == command.IdempotencyKey);
        Assert.Equal(IdempotencyStatus.Completed, stored.Status);
    }
}
