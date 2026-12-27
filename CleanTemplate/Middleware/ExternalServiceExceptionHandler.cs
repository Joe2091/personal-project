using CleanTemplate.Application.Exceptions;
using Microsoft.AspNetCore.Diagnostics;

namespace CleanTemplate.Middleware;

/// <summary>
/// Turns an ExternalServiceException into a standard ProblemDetails (RFC 9457) response, so that
/// controllers need no try/catch. Any other exception is left alone and becomes a plain 500.
/// </summary>
internal sealed class ExternalServiceExceptionHandler(
    IProblemDetailsService problemDetails, ILogger<ExternalServiceExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not ExternalServiceException external)
        {
            return false;
        }

        // The full detail goes to the log; the caller only sees the safe message.
        logger.LogWarning(external, "External service call failed: {Failure}", external.Failure);

        // These codes tell the caller the fault is upstream, not in their request.
        httpContext.Response.StatusCode = external.Failure switch
        {
            ExternalServiceFailure.Timeout => StatusCodes.Status504GatewayTimeout,
            ExternalServiceFailure.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status502BadGateway
        };

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = { Detail = external.Message }
        });
    }
}
