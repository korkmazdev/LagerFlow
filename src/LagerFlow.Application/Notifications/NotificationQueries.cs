using LagerFlow.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace LagerFlow.Application.Notifications;

public class NotificationQueries(IAppDbContext db)
{
    public async Task<IReadOnlyList<NotificationDto>> LatestAsync(int take, CancellationToken ct) =>
        await db.Notifications.AsNoTracking()
            .OrderByDescending(n => n.Id)
            .Take(Math.Clamp(take, 1, 100))
            .Select(n => new NotificationDto(n.Id, n.Kind.ToString(), n.Recipient, n.Title, n.Message, n.EventType, n.OrderId, n.CreatedAtUtc))
            .ToListAsync(ct);
}
