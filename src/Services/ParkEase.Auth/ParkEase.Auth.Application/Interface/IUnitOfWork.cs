namespace ParkEase.Auth.Application.Interface;

/// <summary>
/// Everything saved inside is stored together or not at all, including the events published with IEventPublisher
/// (outbox). An exception undoes all of it.
/// </summary>
public interface IUnitOfWork
{
    Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken ct = default);
}

public static class UnitOfWorkExtensions
{
    public static Task RunAsync(this IUnitOfWork unit, Func<Task> work, CancellationToken ct = default)
        => unit.RunAsync(async () => { await work(); return true; }, ct);
}
