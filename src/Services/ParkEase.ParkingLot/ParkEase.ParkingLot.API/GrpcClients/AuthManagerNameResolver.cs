using Grpc.Core;
using ParkEase.Auth.Grpc;
using ParkEase.ParkingLot.Application.Interfaces;

namespace ParkEase.ParkingLot.API.GrpcClients;

/// <summary>
/// Resolves manager display names with Auth's internal GetUserContacts gRPC call, up to <see cref="BatchSize"/> ids
/// per call. Any failure yields null names and a warning that carries only the gRPC status and a count, never an
/// email or a name, so the admin list always still returns.
/// </summary>
public sealed class AuthManagerNameResolver : IManagerNameResolver
{
    public const int BatchSize = 100; // the limit Auth accepts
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
        var result = managerIds.Distinct().ToDictionary(id => id, _ => (string?)null);

        foreach (var batch in result.Keys.ToList().Chunk(BatchSize))
        {
            foreach (var user in await LookupAsync(batch, ct))
                if (Guid.TryParse(user.UserId, out var id) && result.ContainsKey(id) && !string.IsNullOrWhiteSpace(user.FullName))
                    result[id] = user.FullName.Trim();
        }

        return result;
    }

    private async Task<IReadOnlyList<UserContactMessage>> LookupAsync(Guid[] ids, CancellationToken ct)
    {
        try
        {
            var request = new GetUserContactsRequest();
            request.UserIds.AddRange(ids.Select(id => id.ToString()));

            var response = await _grpc.GetUserContactsAsync(
                request, deadline: DateTime.UtcNow.Add(CallTimeout), cancellationToken: ct);
            return response.Users;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("Manager name lookup failed for {Count} manager(s): {Reason}",
                ids.Length, ex is RpcException rpc ? $"gRPC status {rpc.StatusCode}" : ex.GetType().Name);
            return [];
        }
    }
}
