namespace ParkEase.Auth.Application.DTOs;

/// <summary>
/// Uniform JSON envelope for every API response.
/// { "success": true, "message": null, "data": { ... } }
/// </summary>
public sealed class ApiResponse<T>
{
    public bool                         Success { get; init; }
    public string?                      Message { get; init; }
    public T?                           Data    { get; init; }
    public Dictionary<string, string[]>? Errors  { get; init; }

    private ApiResponse() { }

    public static ApiResponse<T> Ok(T data, string? message = null) =>
        new() { Success = true, Data = data, Message = message };

    public static ApiResponse<T> Fail(string message) =>
        new() { Success = false, Message = message };

    public static ApiResponse<T> ValidationFail(Dictionary<string, string[]> errors) =>
        new() { Success = false, Message = "Validation failed.", Errors = errors };
}