using Microsoft.AspNetCore.Diagnostics;
using SicakSoguk.Api.Services;

namespace SicakSoguk.Api.Middleware;

public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, errorCode, message) = exception switch
        {
            KeyNotFoundException ex => (StatusCodes.Status404NotFound, "NOT_FOUND", ex.Message),
            ArgumentException ex => (StatusCodes.Status400BadRequest, "INVALID_ARGUMENT", ex.Message),
            InvalidOperationException ex => (StatusCodes.Status409Conflict, "INVALID_OPERATION", ex.Message),
            UnauthorizedAccessException ex => (StatusCodes.Status403Forbidden, "FORBIDDEN", ex.Message),
            RateLimitExceededException ex => (StatusCodes.Status429TooManyRequests, "RATE_LIMITED", ex.Message),
            _ => (StatusCodes.Status500InternalServerError, "INTERNAL_ERROR", "Sunucu tarafında beklenmeyen bir hata oluştu.")
        };

        if (statusCode == StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(exception, "Yakalanmayan sunucu hatası ({Path})", httpContext.Request.Path);
        }
        else
        {
            _logger.LogWarning("İş kuralı veya istemci hatası [{Code}]: {Message}", errorCode, message);
        }

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(new
        {
            errorCode,
            message,
            traceId = httpContext.TraceIdentifier,
            utc = DateTimeOffset.UtcNow
        }, cancellationToken);

        return true;
    }
}
