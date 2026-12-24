using Grpc.Core;
using ParkEase.Auth.Grpc;
using ParkEase.ParkingLot.Application.Interfaces;

namespace ParkEase.ParkingLot.API.GrpcClients;

/// <summary>
/// Resolves manager display names through Auth's internal GetUserContact gRPC call.
/// One call per DISTINCT id, at most <see cref="MaxParallelCalls"/> in flight. Any
/// failure (NOT_FOUND, Auth down, timeout, bad payload) yields a null name and a warning
/// log that carries only the manager id and gRPC status — never an email or a name —
/// so the admin list always still returns.
/// </summary>
public sealed class AuthManagerNameResolver : IManagerNameResolver
{
    public const int MaxParallelCalls = 4;
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);

    private readonly AuthInternalService.AuthInternalServiceClient _grpc;
    private readonly ILogger<AuthManagerNameResolver> _logger;

    public AuthManagerNameResolver(
        AuthInternalService.AuthInternalServiceClient grpc,
        ILogger<AuthManagerNameResolver> logger)
    {
        _grpc   = grpc;
        _logger = logger;
    }

    public async Task<IReadOnlyDictionary<Guid, string?>> ResolveAsync(
        IEnumerable<Guid> managerIds, CancellationToken ct = default)
    {
        var distinct = managerIds.Distinct().ToList();
        var result   = new Dictionary<Guid, string?>(distinct.Count);
        if (distinct.Count == 0)
            return result;

        using var gate = new SemaphoreSlim(MaxParallelCalls);

        var lookups = distinct.Select(async id =>
        {
            await gate.WaitAsync(ct);
            try   { return (Id: id, Name: await LookupAsync(id, ct)); }
            finally { gate.Release(); }
        });

        foreach (var (id, name) in await Task.WhenAll(lookups))
            result[id] = name;

        return result;
    }

    private async Task<string?> LookupAsync(Guid managerId, CancellationToken ct)
    {
        try
        {
            var response = await _grpc.GetUserContactAsync(
                new GetUserContactRequest { UserId = managerId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: ct);

            return string.IsNullOrWhiteSpace(response.FullName) ? null : response.FullName.Trim();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // the caller went away — not a lookup failure
        }
        catch (RpcException ex) when (ct.IsCancellationRequested && ex.StatusCode == StatusCode.Cancelled)
        {
            throw;
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(
                "Manager name lookup failed for manager {ManagerId}: gRPC status {Status}",
                managerId, ex.StatusCode);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "Manager name lookup failed for manager {ManagerId}: {ErrorType}",
                managerId, ex.GetType().Name);
            return null;
        }
    }
}
