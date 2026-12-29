using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Idempotency;
using PayLink.Host.Configuration;
using PayLink.Host.Persistence;
using PayLink.Shared.Exceptions;


namespace PayLink.Host.Behaviors;

public class IdempotencyBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private readonly PayLinkDbContext _dbContext;
    private readonly IdempotencySettings _settings;

    public IdempotencyBehavior(PayLinkDbContext dbContext, IOptions<IdempotencySettings> settings)
    {
        _dbContext = dbContext;
        _settings = settings.Value;
    }

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is not IIdempotentCommand idempotentCommand)
            return await next();

        var requestJson = JsonSerializer.Serialize(request);
        var bodyHash = ComputeSha256Hash(requestJson);

        var existingRecord = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(x => x.Key == idempotentCommand.IdempotencyKey, cancellationToken);

        IdempotencyRecord ownedRecord;
        DateTime ownedCreatedAt;

        if (existingRecord != null)
        {
            if (existingRecord.BodyHash != bodyHash)
                throw new PayloadMismatchException("Used Idempotency Key on a different request body!");

            if (existingRecord.Status == IdempotencyStatus.Completed && existingRecord.ResponseBody != null)
                return JsonSerializer.Deserialize<TResponse>(existingRecord.ResponseBody)!;

            var timeSinceCreated = DateTime.UtcNow - existingRecord.CreatedAt;
            if (existingRecord.Status == IdempotencyStatus.Started && timeSinceCreated < TimeSpan.FromMinutes(_settings.StaleProcessingMinutes))
                throw new ConflictException("Request is currently being processed!");

            if (existingRecord.Status == IdempotencyStatus.Started && timeSinceCreated >= TimeSpan.FromMinutes(_settings.StaleProcessingMinutes))
            {
                ownedCreatedAt = DateTime.UtcNow;
                existingRecord.CreatedAt = ownedCreatedAt;
                _dbContext.IdempotencyRecords.Update(existingRecord);
                await _dbContext.SaveChangesAsync(cancellationToken);
                ownedRecord = existingRecord;
            }
            else
            {
                throw new ConflictException("Idempotency key cannot be reused in its current state.");
            }
        }
        else
        {
            ownedCreatedAt = DateTime.UtcNow;
            var newRecord = new IdempotencyRecord
            {
                Key = idempotentCommand.IdempotencyKey,
                BodyHash = bodyHash,
                Status = IdempotencyStatus.Started,
                CreatedAt = ownedCreatedAt
            };

            _dbContext.IdempotencyRecords.Add(newRecord);

            try
            {
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                throw new ConflictException("A duplicate request was detected. Please wait.");
            }

            ownedRecord = newRecord;
        }

        TResponse response;
        try
        {
            response = await next();
        }
        catch (BaseException)
        {
            // Business/domain failures happen before money is committed, so release the owned Started
            // record and let the client retry immediately. Unexpected failures (timeouts, crashes,
            // cancellations) keep the Started record so a blind retry gets 409 instead of risking a
            // double charge; DatabaseCleanupService expires abandoned rows after the retention TTL.
            await RemoveOwnedStartedRecordAsync(ownedRecord.Id, idempotentCommand.IdempotencyKey, bodyHash, ownedCreatedAt);
            throw;
        }

        var recordToComplete = await _dbContext.IdempotencyRecords
            .FirstAsync(x => x.Id == ownedRecord.Id, cancellationToken);

        recordToComplete.Status = IdempotencyStatus.Completed;
        recordToComplete.ResponseBody = JsonSerializer.Serialize(response);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return response;
    }

    private async Task RemoveOwnedStartedRecordAsync(Guid recordId, string key, string bodyHash, DateTime ownedCreatedAt)
    {
        if (_dbContext.Database.IsRelational())
        {
            await _dbContext.IdempotencyRecords
                .Where(x => x.Id == recordId
                         && x.Key == key
                         && x.BodyHash == bodyHash
                         && x.Status == IdempotencyStatus.Started
                         && x.CreatedAt == ownedCreatedAt)
                .ExecuteDeleteAsync(CancellationToken.None);
            return;
        }

        _dbContext.ChangeTracker.Clear();

        var recordToRemove = await _dbContext.IdempotencyRecords
            .FirstOrDefaultAsync(
                x => x.Id == recordId
                  && x.Key == key
                  && x.BodyHash == bodyHash
                  && x.Status == IdempotencyStatus.Started
                  && x.CreatedAt == ownedCreatedAt,
                CancellationToken.None);

        if (recordToRemove != null)
        {
            _dbContext.IdempotencyRecords.Remove(recordToRemove);
            await _dbContext.SaveChangesAsync(CancellationToken.None);
        }
    }

    private static string ComputeSha256Hash(string rawData)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawData));
        return Convert.ToHexString(bytes);
    }
}