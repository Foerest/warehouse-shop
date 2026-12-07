using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using WarehouseShop.Domain.Exceptions;

namespace WarehouseShop.Api.Middleware;

public sealed partial class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        (int statusCode, string title, string type) = exception switch
        {
            DomainValidationException or ArgumentException => (
                StatusCodes.Status400BadRequest,
                "Invalid request.",
                "https://tools.ietf.org/html/rfc9110#section-15.5.1"),
            WarehouseNotFoundException or VehicleNotFoundException => (
                StatusCodes.Status404NotFound,
                "Resource not found.",
                "https://tools.ietf.org/html/rfc9110#section-15.5.5"),
            VehicleAlreadySoldException or ConcurrencyConflictException => (
                StatusCodes.Status409Conflict,
                "Resource conflict.",
                "https://tools.ietf.org/html/rfc9110#section-15.5.10"),
            VehicleNotLicensedException => (
                StatusCodes.Status422UnprocessableEntity,
                "Business rule violation.",
                "https://tools.ietf.org/html/rfc9110#section-15.5.21"),
            _ => (
                StatusCodes.Status500InternalServerError,
                "An unexpected error occurred.",
                "https://tools.ietf.org/html/rfc9110#section-15.6.1"),
        };

        if (statusCode >= 500)
        {
            LogUnhandled(_logger, httpContext.Request.Path, exception);
        }
        else
        {
            LogHandled(_logger, statusCode, httpContext.Request.Path, exception.Message);
        }

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = statusCode >= 500 ? "An unexpected error occurred while processing the request." : exception.Message,
            Type = type,
            Instance = httpContext.Request.Path,
        };

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken).ConfigureAwait(false);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Handled domain/request error {StatusCode} on {Path}: {Detail}")]
    private static partial void LogHandled(ILogger logger, int statusCode, string path, string detail);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled server error on {Path}")]
    private static partial void LogUnhandled(ILogger logger, string path, Exception exception);
}
