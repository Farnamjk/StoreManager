namespace StoreManager.Api.Middleware;

/// <summary>
/// Adds security headers to every response. The Kestrel "Server" header
/// itself is disabled via ConfigureKestrel (AddServerHeader = false) —
/// this middleware covers the rest. CSP is intentionally not set: a
/// strict policy would break the Swagger UI (inline scripts).
/// </summary>
public class SecurityHeadersMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            headers.Remove("Server");
            return Task.CompletedTask;
        });

        await next(context);
    }
}
