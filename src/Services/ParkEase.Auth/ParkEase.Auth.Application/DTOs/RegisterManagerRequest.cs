namespace ParkEase.Auth.Application.DTOs;


public sealed record RegisterManagerRequest(
    string FullName,
    string Email,
    string Password,
    string Phone,
    string BusinessName,
    string ParkingAddress
);