namespace ParkEase.ParkingLot.Application.Interfaces;

/// <summary>
/// Looks up manager display names (owned by the Auth service). Used ONLY by the admin
/// list endpoints. A manager that cannot be resolved maps to null; implementations
/// must never throw for a per-manager failure.
/// </summary>
public interface IManagerNameResolver
{
    Task<IReadOnlyDictionary<Guid, string?>> ResolveAsync(
        IEnumerable<Guid> managerIds, CancellationToken ct = default);
}
