using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using StoreManager.Application.Common;

namespace StoreManager.Api.Middleware;

/// <summary>
/// Converts domain/service exceptions into RFC 7807 ProblemDetails responses
/// so the API never leaks a stack trace and every error has the same shape.
/// </summary>
public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception while processing {Method} {Path}",
                context.Request.Method, context.Request.Path);
            await WriteProblemAsync(context, ex);
        }
    }

    private static async Task WriteProblemAsync(HttpContext context, Exception ex)
    {
        var (status, title) = ex switch
        {
            KeyNotFoundException => (HttpStatusCode.NotFound, "Resource not found."),
            ConcurrencyConflictException => (HttpStatusCode.Conflict, "The resource was changed by someone else."),
            InvalidOperationException => (HttpStatusCode.BadRequest, "The request could not be completed."),
            UnauthorizedAccessException => (HttpStatusCode.Unauthorized, "Authentication failed."),
            _ => (HttpStatusCode.InternalServerError, "An unexpected error occurred.")
        };

        var problem = new ProblemDetails
        {
            Status = (int)status,
            Title = title,
            Detail = ex.Message,
            Instance = context.Request.Path
        };

        context.Response.StatusCode = (int)status;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
    }
}
