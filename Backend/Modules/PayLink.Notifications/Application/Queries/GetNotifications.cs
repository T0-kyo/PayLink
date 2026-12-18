using System.Text.Json.Serialization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PayLink.Contracts.Data;
using PayLink.Notifications.Domain;

namespace PayLink.Notifications.Application.Queries;

public sealed record GetNotificationsQuery(Guid? PaymentId, Guid? AccountId)
    : IRequest<IReadOnlyList<NotificationDto>>;

public sealed record NotificationDto(
    Guid Id,
    Guid AccountId,
    Guid? PaymentId,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] NotificationChannel Channel,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] NotificationTrigger Trigger,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] NotificationStatus Status,
    int RetryCount,
    string? LastError,
    DateTime CreatedAt,
    DateTime? SentAt);

/// <summary>Read side (CQRS): no domain entities returned, AsNoTracking, projected straight to a DTO.</summary>
internal sealed class GetNotificationsQueryHandler(
    IApplicationDbContext db,
    IOptions<NotificationSettings> options)
    : IRequestHandler<GetNotificationsQuery, IReadOnlyList<NotificationDto>>
{
    public async Task<IReadOnlyList<NotificationDto>> Handle(GetNotificationsQuery request, CancellationToken ct)
    {
        IQueryable<Notification> query = db.Set<Notification>().AsNoTracking();

        if (request.PaymentId is { } paymentId)
            query = query.Where(n => n.PaymentId == paymentId);

        if (request.AccountId is { } accountId)
            query = query.Where(n => n.AccountId == accountId);

        return await query
            .OrderByDescending(n => n.CreatedAt)
            .Take(options.Value.MaxQueryResults)
            .Select(n => new NotificationDto(
                n.Id, n.AccountId, n.PaymentId, n.Channel, n.Trigger, n.Status,
                n.RetryCount, n.LastError, n.CreatedAt, n.SentAt))
            .ToListAsync(ct);
    }
}
