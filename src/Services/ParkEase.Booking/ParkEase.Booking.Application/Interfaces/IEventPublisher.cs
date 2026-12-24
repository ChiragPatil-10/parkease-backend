using ParkEase.Booking.Domain.Events;

namespace ParkEase.Booking.Application.Interfaces;

public interface IEventPublisher
{
    Task PublishAsync<T>(T domainEvent, CancellationToken ct = default) where T : IDomainEvent;
}
