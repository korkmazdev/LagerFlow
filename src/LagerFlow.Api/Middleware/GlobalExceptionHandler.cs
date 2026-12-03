using FluentValidation;
using LagerFlow.Application.Auth;
using LagerFlow.Application.Common;
using LagerFlow.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace LagerFlow.Api.Middleware;

/// <summary>
/// Turns exceptions into RFC 7807 ProblemDetails. Unknown exceptions are logged
/// but the client only gets a generic 500 - no stack traces or SQL in responses.
/// </summary>
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IProblemDetailsService problemDetails)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        var (status, title, detail) = ex switch
        {
            ValidationException => (400, "Validation failed", null),
            DomainException => (400, "Business rule violated", ex.Message),
            NotFoundException => (404, "Not found", ex.Message),
            ConflictException => (409, "Conflict", ex.Message),
            AuthException => (401, "Authentication failed", ex.Message),
            _ => (500, "Something went wrong", (string?)null)
        };

        if (status == 500)
            logger.LogError(ex, "Unhandled exception for {Method} {Path}", ctx.Request.Method, ctx.Request.Path);

        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions["traceId"] = ctx.TraceIdentifier;

        if (ex is ValidationException ve)
        {
            problem.Extensions["errors"] = ve.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
        }

        ctx.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = ctx,
            ProblemDetails = problem,
            Exception = ex
        });
    }
}
