using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Application.Exceptions;

namespace ParkEase.Booking.API.Middleware;

public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate                      _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IWebHostEnvironment                  _env;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IWebHostEnvironment env)
    {
        _next   = next;
        _logger = logger;
        _env    = env;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await _next(ctx);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception: {Type} — {Message}",
                ex.GetType().Name, ex.Message);
            await WriteErrorAsync(ctx, ex);
        }
    }

    private Task WriteErrorAsync(HttpContext ctx, Exception ex)
    {
        if (ctx.Response.HasStarted)
            return Task.CompletedTask;

        // Order matters — DbUpdateConcurrencyException BEFORE InvalidOperationException
        var (statusCode, message) = ex switch
        {
            DbUpdateConcurrencyException    _  => (HttpStatusCode.Conflict,           "Booking was modified concurrently — please retry."),
            global::Grpc.Core.RpcException { StatusCode: global::Grpc.Core.StatusCode.Unavailable or global::Grpc.Core.StatusCode.DeadlineExceeded }
                                               => (HttpStatusCode.ServiceUnavailable, "Part of ParkEase is not answering right now. Please try again in a moment."),
            InvalidOperationException       e  => (HttpStatusCode.Conflict,           e.Message),
            ServiceUnavailableException     e  => (HttpStatusCode.ServiceUnavailable, e.Message),
            NotOwnerException               e  => (HttpStatusCode.Forbidden,          e.Message),
            UnauthorizedAccessException     e  => (HttpStatusCode.Unauthorized,       e.Message),
            ArgumentException               e  => (HttpStatusCode.BadRequest,         e.Message),
            KeyNotFoundException            e  => (HttpStatusCode.NotFound,           e.Message),
            FluentValidation.ValidationException e
                                               => (HttpStatusCode.UnprocessableEntity, e.Message),
            _                                  => (HttpStatusCode.InternalServerError, BuildErrorMessage(ex))
        };

        ctx.Response.ContentType = "application/json";
        ctx.Response.StatusCode  = (int)statusCode;

        var body = JsonSerializer.Serialize(
            ApiResponse<object>.Fail(message),
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

        return ctx.Response.WriteAsync(body);
    }

    private string BuildErrorMessage(Exception ex)
    {
        if (!_env.IsDevelopment())
            return "An unexpected error occurred. Please try again later.";

        // In Development: walk the full inner exception chain so DB errors are visible
        var messages = new List<string>();
        var current  = ex;
        while (current != null)
        {
            messages.Add($"[{current.GetType().Name}] {current.Message}");
            current = current.InnerException;
        }
        return string.Join(" → ", messages);
    }
}
