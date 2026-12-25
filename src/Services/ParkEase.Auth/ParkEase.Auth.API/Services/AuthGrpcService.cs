using Grpc.Core;
using ParkEase.Auth.Application.Interface;
using ParkEase.Auth.Grpc;

namespace ParkEase.Auth.API.Services;

/// <summary>
/// gRPC entry point for Auth's internal user-contact lookup, called by
/// Notification over gRPC. Mirrors InternalController.GetUserContact — both
/// delegate to the same <see cref="IAdminService"/>, so there is no
/// duplicated business logic between this and the REST controller.
///
/// Internal-service auth (X-Internal-Key) is enforced by
/// <see cref="Grpc.InternalKeyAuthInterceptor"/>, registered globally in
/// Program.cs — same pattern as every other server converted in this
/// migration (Spot, ParkingLot, Vehicle, Booking).
/// </summary>
public sealed class AuthGrpcService : AuthInternalService.AuthInternalServiceBase
{
    private readonly IAdminService _adminService;

    public AuthGrpcService(IAdminService adminService)
    {
        _adminService = adminService;
    }

    public override async Task<UserContactMessage> GetUserContact(
        GetUserContactRequest request, ServerCallContext context)
    {
        var userId = ParseGuid(request.UserId, nameof(request.UserId));

        try
        {
            var user = await _adminService.GetUserByIdAsync(userId, context.CancellationToken);
            return new UserContactMessage
            {
                UserId   = user.UserId.ToString(),
                Email    = user.Email,
                FullName = user.FullName,
            };
        }
        catch (KeyNotFoundException)
        {
            // Mirrors the old REST client's failure -> null mapping.
            throw new RpcException(new Status(StatusCode.NotFound, $"User '{userId}' was not found."));
        }
    }

    public const int MaxContacts = 100;

    public override async Task<UserContactsMessage> GetUserContacts(
        GetUserContactsRequest request, ServerCallContext context)
    {
        if (request.UserIds.Count > MaxContacts)
            throw new RpcException(new Status(StatusCode.InvalidArgument, $"At most {MaxContacts} users per call."));

        var ids      = request.UserIds.Select(id => ParseGuid(id, nameof(request.UserIds))).ToList();
        var response = new UserContactsMessage();
        foreach (var user in await _adminService.GetContactsAsync(ids, context.CancellationToken))
            response.Users.Add(new UserContactMessage
            {
                UserId = user.UserId.ToString(), Email = user.Email, FullName = user.FullName
            });
        return response;
    }

    private static Guid ParseGuid(string value, string fieldName)
    {
        if (!Guid.TryParse(value, out var parsed))
            throw new RpcException(new Status(StatusCode.InvalidArgument, $"'{fieldName}' is not a valid GUID."));

        return parsed;
    }
}
