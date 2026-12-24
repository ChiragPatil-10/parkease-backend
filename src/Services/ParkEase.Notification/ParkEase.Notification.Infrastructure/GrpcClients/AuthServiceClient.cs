using Grpc.Core;
using Microsoft.Extensions.Logging;
using ParkEase.Auth.Grpc;
using ParkEase.Notification.Application.Interfaces;

namespace ParkEase.Notification.Infrastructure.GrpcClients;

/// <summary>
/// gRPC-based implementation of IAuthServiceClient — replaces the deleted
/// HttpClients/AuthServiceClient.cs (Notification's only internal HTTP
/// client; HttpClients/ has been removed entirely as a result). Sixth and
/// final pair of ParkEase's internal-calls migration — every synchronous
/// service-to-service call in the system is now gRPC.
/// </summary>
public sealed class AuthServiceClient : IAuthServiceClient
{
    private readonly AuthInternalService.AuthInternalServiceClient _grpc;
    private readonly ILogger<AuthServiceClient> _logger;

    public AuthServiceClient(AuthInternalService.AuthInternalServiceClient grpc, ILogger<AuthServiceClient> logger)
    {
        _grpc   = grpc;
        _logger = logger;
    }

    public async Task<UserContactInfo?> GetUserContactAsync(Guid userId, CancellationToken ct = default)
    {
        try
        {
            var request = new GetUserContactRequest { UserId = userId.ToString() };
            var response = await _grpc.GetUserContactAsync(request, cancellationToken: ct);

            return new UserContactInfo(Guid.Parse(response.UserId), response.Email, response.FullName);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            // Mirrors the old REST client's failure -> null mapping.
            return null;
        }
        catch (RpcException ex)
        {
            _logger.LogError(ex, "gRPC call to Auth service failed for GetUserContact({UserId})", userId);
            throw;
        }
    }
}
