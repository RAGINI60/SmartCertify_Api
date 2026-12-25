using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using static SmartCertify.Application.Exceptions.AppExceptions;

namespace SmartCertify.API;

/// <summary>
/// Turns exceptions thrown anywhere in a request into a ProblemDetails JSON response
/// ({ status, title, detail }) with the right status code, instead of an empty 500.
/// Unexpected errors are logged with full details but the client only gets a generic message.
/// </summary>
public sealed class GlobalExceptionHandler(IProblemDetailsService problemDetails, ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var (status, title, detail) = exception switch
        {
            NotFoundException e     => (StatusCodes.Status404NotFound, "Not found", e.Message),
            KeyNotFoundException e  => (StatusCodes.Status404NotFound, "Not found", e.Message),
            ConflictException e     => (StatusCodes.Status409Conflict, "Conflict", e.Message),
            BadRequestException e   => (StatusCodes.Status400BadRequest, "Bad request", e.Message),
            UnauthorizedAccessException => (StatusCodes.Status403Forbidden, "Forbidden", "You don't have access to this."),
            OperationCanceledException when http.RequestAborted.IsCancellationRequested
                                    => (499, "Request cancelled", "The client closed the request."),
            _                       => (StatusCodes.Status500InternalServerError, "Server error",
                                        "Something went wrong on our side. Please try again later."),
        };

        if (status >= 500)
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", http.Request.Method, http.Request.Path);
        else
            logger.LogInformation("{Status} for {Method} {Path}: {Message}", status, http.Request.Method, http.Request.Path, exception.Message);

        http.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            Exception = exception,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = detail },
        });
    }
}
