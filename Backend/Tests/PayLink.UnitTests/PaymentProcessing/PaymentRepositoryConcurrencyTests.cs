using System.Net;
using Microsoft.EntityFrameworkCore;
using PayLink.PaymentProcessing.Domain;
using PayLink.PaymentProcessing.Infrastructure.Persistence;
using PayLink.Shared.Exceptions;
using PayLink.Shared.ValueObjects;
using PayLink.UnitTests.Support;

namespace PayLink.Tests.PaymentProcessing;

/// <summary>
/// Two payments on one wallet race on the optimistic Version token. The loser used to surface as an
/// unhandled DbUpdateConcurrencyException, i.e. HTTP 500; it must be a retryable 409 and the
/// protection itself must stay in place (nothing is written when the save loses).
/// </summary>
public class PaymentRepositoryConcurrencyTests
{
    [Fact]
    public async Task SaveAsync_ConcurrentWalletUpdate_SurfacesAsConflictNotServerError()
    {
        var db = new FakeDbContext();
        db.RegisterSet(new List<Payment>());
        db.SaveException = new DbUpdateConcurrencyException(
            "The database operation was expected to affect 1 row(s), but actually affected 0 row(s).");

        var repo = new EfPaymentRepository(db);
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO", new Money(400.00m), "METER-001");

        var ex = await Assert.ThrowsAsync<ConcurrentUpdateException>(() => repo.SaveAsync(payment));

        Assert.Equal(HttpStatusCode.Conflict, ex.StatusCode);
        Assert.IsType<DbUpdateConcurrencyException>(ex.InnerException);
        Assert.Equal(1, db.SaveCount);
    }

    [Fact]
    public async Task SaveAsync_OtherFailure_IsNotTurnedIntoAConflict()
    {
        var db = new FakeDbContext();
        db.RegisterSet(new List<Payment>());
        db.SaveException = new InvalidOperationException("connection terminated unexpectedly");

        var repo = new EfPaymentRepository(db);
        var payment = new Payment(Guid.NewGuid(), Guid.NewGuid(), "ELECTRO", new Money(400.00m), "METER-001");

        await Assert.ThrowsAsync<InvalidOperationException>(() => repo.SaveAsync(payment));
    }
}
