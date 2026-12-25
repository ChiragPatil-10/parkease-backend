using System.Net;
using System.Text.Json;
using FluentValidation;
using ParkEase.Auth.Application.DTOs;
using ParkEase.Auth.Application.Services;

namespace ParkEase.Auth.API.Middleware;

/// <summary>
/// Catches all unhandled exceptions and maps them to consistent JSON error responses.
/// Must be registered BEFORE UseAuthentication / UseAuthorization.
/// </summary>
public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate                      _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next   = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await _next(ctx);
        }
        catch (ValidationException ex)
        {
            // Group errors by field name and return them all
            var errors = ex.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(e => e.ErrorMessage).ToArray());

            ctx.Response.ContentType = "application/json";
            ctx.Response.StatusCode  = (int)HttpStatusCode.UnprocessableEntity;

            var body = JsonSerializer.Serialize(
                ApiResponse<object>.ValidationFail(errors),
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

            await ctx.Response.WriteAsync(body);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception: {Message}", ex.Message);
            await WriteErrorAsync(ctx, ex);
        }
    }

    private static Task WriteErrorAsync(HttpContext ctx, Exception ex)
    {
        if (ctx.Response.HasStarted)
            return Task.CompletedTask;

        var (statusCode, message) = ex switch
        {
            TooManyLoginAttemptsException      e => (HttpStatusCode.TooManyRequests, e.Message),
            InvalidPasswordResetTokenException e => (HttpStatusCode.BadRequest, e.Message),
            InvalidOperationException   e => (HttpStatusCode.Conflict,           e.Message),
            UnauthorizedAccessException e => (HttpStatusCode.Unauthorized,        e.Message),
            ArgumentException           e => (HttpStatusCode.BadRequest,          e.Message),
            KeyNotFoundException        e => (HttpStatusCode.NotFound,            e.Message),
            _                             => (HttpStatusCode.InternalServerError,
                                             "An unexpected error occurred. Please try again later.")
        };

        if (ex is TooManyLoginAttemptsException { RetryAfter: var wait })
            ctx.Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString();

        ctx.Response.ContentType = "application/json";
        ctx.Response.StatusCode  = (int)statusCode;

        var body = JsonSerializer.Serialize(
            ApiResponse<object>.Fail(message),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        return ctx.Response.WriteAsync(body);
    }
}