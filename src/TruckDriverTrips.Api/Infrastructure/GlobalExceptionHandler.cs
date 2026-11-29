using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using TruckDriverTrips.Api.Services;
using TruckDriverTrips.Api.Storage;

namespace TruckDriverTrips.Api.Infrastructure;

public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException &&
            (cancellationToken.IsCancellationRequested || httpContext.RequestAborted.IsCancellationRequested))
        {
            return false;
        }

        _logger.LogError(exception, "Unhandled exception.");

        var isGeoapifyFailure = exception is GeoapifyServiceException;
        var isStorageConflict = exception is StorageConflictException;
        var statusCode = isGeoapifyFailure
            ? StatusCodes.Status503ServiceUnavailable
            : isStorageConflict
                ? StatusCodes.Status409Conflict
            : StatusCodes.Status500InternalServerError;
        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = isGeoapifyFailure
                ? "The city search service is temporarily unavailable."
                : isStorageConflict
                    ? "The resource was modified by another request."
                : "An unexpected error occurred.",
            Type = $"https://httpstatuses.com/{statusCode}",
            Instance = httpContext.Request.Path
        };

        httpContext.Response.StatusCode = problemDetails.Status.Value;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken: cancellationToken);
        return true;
    }
}
