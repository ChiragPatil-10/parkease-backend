using ParkEase.Notification.Domain.Entities;

namespace ParkEase.Notification.Domain.Interfaces;

public interface INotificationRepository
{
    Task AddAsync(NotificationLog log, CancellationToken ct = default);

    Task<IReadOnlyList<NotificationLog>> GetHistoryForRecipientAsync(
        string recipientEmail, int page, int pageSize, CancellationToken ct = default);
}
