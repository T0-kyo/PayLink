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
                existingRecord.CreatedAt = DateTime.UtcNow;
                _dbContext.IdempotencyRecords.Update(existingRecord);
                await _dbContext.SaveChangesAsync(cancellationToken);
            }
        }
        else
        {
            var newRecord = new IdempotencyRecord
            {
                Key = idempotentCommand.IdempotencyKey,
                BodyHash = bodyHash,
                Status = IdempotencyStatus.Started,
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
        }

        var response = await next();

        existingRecord ??= await _dbContext.IdempotencyRecords.FirstAsync(x => x.Key == idempotentCommand.IdempotencyKey, cancellationToken);
        
        existingRecord.Status = IdempotencyStatus.Completed;
        existingRecord.ResponseBody = JsonSerializer.Serialize(response);
        
        await _dbContext.SaveChangesAsync(cancellationToken);

        return response;
    }

    private static string ComputeSha256Hash(string rawData)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawData));
        return Convert.ToHexString(bytes);
    }
}