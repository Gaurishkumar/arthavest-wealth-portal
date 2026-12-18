using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Common;
using WealthPortal.Domain.Common;
using WealthPortal.Infrastructure.Persistence;

namespace WealthPortal.Api.Middleware;

/// <summary>The single place where exceptions become HTTP responses. Controllers contain no try/catch.</summary>
internal sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetails, ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
            return true; // the caller went away; nobody is left to answer

        var (status, title, code, detail) = Map(exception);
        if (status == StatusCodes.Status500InternalServerError)
            logger.LogError(exception, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);
        else
            logger.LogInformation("Request refused with {Status} ({Code})", status, code);

        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions["errorCode"] = code;
        problem.Extensions["correlationId"] = context.Items[CorrelationIdMiddleware.ItemKey];
        if (exception is InputValidationException validation)
            problem.Extensions["errors"] = validation.Errors;

        context.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    private static (int Status, string Title, string Code, string Detail) Map(Exception exception) => exception switch
    {
        DomainException e => (422, "Request not allowed", e.Code, e.Message),
        InputValidationException e => (400, "Validation failed", "validation_failed", e.Message),
        NotFoundException e => (404, "Not found", "not_found", e.Message),
        ConflictException e => (409, "Conflict", e.Code, e.Message),
        AuthenticationFailedException e => (401, "Sign-in required", e.Code, e.Message),
        DbUpdateConcurrencyException => (409, "Conflict", "stale_data",
            "Someone else changed this in the meantime. Reload and try again."),
        DbUpdateException e when DbErrors.IsUniqueViolation(e) => (409, "Conflict", "duplicate",
            "This already exists. Reload and try again."),
        BadHttpRequestException { StatusCode: 413 } => (413, "File too large", "too_large", "The file must be 5 MB or smaller."),
        BadHttpRequestException e => (e.StatusCode, "Bad request", "bad_request", "The request could not be read."),
        // Never send an unexpected exception's message to the browser: it may contain internals.
        _ => (500, "Something went wrong", "server_error", "An unexpected error occurred. Please try again."),
    };
}
