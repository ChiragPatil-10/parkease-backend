using Microsoft.EntityFrameworkCore;
using ParkEase.Notification.Application.Mapping;
using ParkEase.Notification.Domain.Entities;
using ParkEase.Notification.Domain.Interfaces;

namespace ParkEase.Notification.Infrastructure.Data.Repositories;

public sealed class NotificationRepository : INotificationRepository
{
    private readonly NotificationDbContext _db;

    public NotificationRepository(NotificationDbContext db) => _db = db;

    public async Task AddAsync(NotificationLog log, CancellationToken ct = default)
    {
        await _db.NotificationLogs.AddAsync(log, ct);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<NotificationLog>> GetHistoryForRecipientAsync(
        string recipientEmail, int page, int pageSize, CancellationToken ct = default)
    {
        var email = recipientEmail.Trim().ToLowerInvariant();
        (page, pageSize) = HistoryPaging.Clamp(page, pageSize);

        return await _db.NotificationLogs
            .AsNoTracking()
            .Where(n => n.RecipientEmail == email)
            .OrderByDescending(n => n.SentAt)
            .ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);
    }
}
