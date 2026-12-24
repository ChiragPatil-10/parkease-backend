using ParkEase.Auth.Domain.Enums;

namespace ParkEase.Auth.Application.DTOs;

 
public sealed record RegisterDriverRequest(
    string  FullName,
    string  Email,
    string  Password,
    string? Phone = null
);