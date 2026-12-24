namespace ParkEase.Auth.Application.DTOs;

public sealed record LoginRequest
(
    string Email,
    string Password
);