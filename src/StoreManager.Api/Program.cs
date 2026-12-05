using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using Asp.Versioning;
using Hangfire;
using Hangfire.Dashboard;
using Hangfire.InMemory;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using Serilog.Events;
using Swashbuckle.AspNetCore.SwaggerGen;
using StoreManager.Api.Hubs;
using StoreManager.Api.Middleware;
using StoreManager.Api.Notifications;
using StoreManager.Application.Interfaces;
using StoreManager.Application.Services;
using StoreManager.Infrastructure.Caching;
using StoreManager.Infrastructure.Email;
using StoreManager.Infrastructure.Files;
using StoreManager.Infrastructure.Jobs;
using StoreManager.Infrastructure.Payments;
using StoreManager.Infrastructure.Persistence;
using StoreManager.Infrastructure.Persistence.Seed;
using StoreManager.Infrastructure.Security;

// --- Serilog: structured logging to console + rolling file logs.
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Application", "StoreManager")
    .WriteTo.Console()
    .WriteTo.File("logs/log-.txt", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14)
    .CreateLogger();

try
{
    // Content root = the exe folder, not the launch working directory:
    // appsettings.json must be found next to the exe even when launched
    // from another folder (a terminal, a shortcut, or Wine).
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions
    {
        Args = args,
        ContentRootPath = AppContext.BaseDirectory
    });

    builder.Host.UseSerilog();

    // Fixed demo URL (override with "Urls" in appsettings or ASPNETCORE_URLS).
    builder.WebHost.UseUrls(builder.Configuration["Urls"] ?? "http://localhost:5000");
    // Do not leak the server banner.
    builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

    builder.Services.AddHttpContextAccessor();

    // --- Database: SQLite by default; set Database:Provider=Postgres
    // (and the Postgres connection string) to use PostgreSQL instead.
    builder.Services.AddDbContext<AppDbContext>((sp, options) =>
    {
        var provider = builder.Configuration["Database:Provider"] ?? "Sqlite";
        if (provider.Equals("Postgres", StringComparison.OrdinalIgnoreCase))
            options.UseNpgsql(builder.Configuration.GetConnectionString("Postgres"));
        else
        {
            // Resolve a relative SQLite file against the exe folder, not the
            // process working directory: launching from another folder (a
            // terminal, a shortcut, or Wine) must not move or break the DB.
            var csb = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(
                builder.Configuration.GetConnectionString("Default") ?? "Data Source=store.db");
            if (!Path.IsPathRooted(csb.DataSource))
                csb.DataSource = Path.Combine(AppContext.BaseDirectory, csb.DataSource);
            options.UseSqlite(csb.ToString());
        }
        options.AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>());
    });
    builder.Services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
    builder.Services.AddScoped<DbSeeder>();
    builder.Services.AddScoped<AuditSaveChangesInterceptor>();

    // --- Application services
    builder.Services.AddScoped<IProductService, ProductService>();
    builder.Services.AddScoped<ICategoryService, CategoryService>();
    builder.Services.AddScoped<ICustomerService, CustomerService>();
    builder.Services.AddScoped<IOrderService, OrderService>();
    builder.Services.AddScoped<IAuthService, AuthService>();
    builder.Services.AddScoped<IAuditService, AuditService>();
    builder.Services.AddScoped<ICouponService, CouponService>();
    builder.Services.AddScoped<IInventoryService, InventoryService>();
    builder.Services.AddScoped<INotificationService, NotificationService>();
    builder.Services.AddScoped<IPaymentService, PaymentService>();

    // --- Batch B infrastructure: cache (Redis with in-memory fallback),
    // email (SMTP or log-only), sandbox payment gateway, product images.
    builder.Services.AddMemoryCache();
    builder.Services.AddSingleton<ICacheService, HybridCacheService>();
    builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
    builder.Services.AddScoped<IPaymentGateway, SandboxPaymentGateway>();
    builder.Services.AddScoped<IProductImageStore, ProductImageStore>();
    builder.Services.AddScoped<INotificationPublisher, SignalRNotificationPublisher>();
    builder.Services.AddScoped<MaintenanceJobs>();

    // --- SignalR (real-time notifications) + Hangfire (background jobs).
    builder.Services.AddSignalR();
    builder.Services.AddHangfire(config => config.UseInMemoryStorage());
    builder.Services.AddHangfireServer();

    // --- Security
    builder.Services.AddScoped<IPasswordHasher, PasswordHasher>();
    builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();

    var jwt = builder.Configuration.GetSection("Jwt");
    var jwtKey = jwt["Key"];
    if (string.IsNullOrWhiteSpace(jwtKey))
        throw new InvalidOperationException("Jwt:Key is missing from configuration (appsettings.json).");
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwt["Issuer"],
                ValidAudience = jwt["Audience"],
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
                ClockSkew = TimeSpan.FromMinutes(1)
            };

            // SignalR and the Hangfire dashboard run in a browser, where the
            // Authorization header is not available: accept ?access_token=...
            // on those paths only.
            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var path = context.HttpContext.Request.Path;
                    if ((path.StartsWithSegments("/hubs") || path.StartsWithSegments("/hangfire"))
                        && context.Request.Query.TryGetValue("access_token", out var token))
                    {
                        context.Token = token;
                    }
                    return Task.CompletedTask;
                }
            };
        });

    // Roles keep working as before; policies express intent per resource.
    builder.Services.AddAuthorization(options =>
    {
        options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
        options.AddPolicy("CanManageProducts", policy => policy.RequireRole("Admin"));
        options.AddPolicy("CanManageCategories", policy => policy.RequireRole("Admin"));
        options.AddPolicy("CanManageCustomers", policy => policy.RequireRole("Admin"));
        options.AddPolicy("CanManageOrders", policy => policy.RequireRole("Admin"));
    });

    // --- CORS: origins come from appsettings (Cors:AllowedOrigins).
    var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
        ?? new[] { "http://localhost:5000", "http://localhost:3000" };
    builder.Services.AddCors(options =>
    {
        options.AddPolicy("Default", policy => policy
            .WithOrigins(corsOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
    });

    // --- Rate limiting: strict on auth (5/min per IP), moderate globally.
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, token) =>
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.HttpContext.Response.ContentType = "application/problem+json";
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many requests.",
                Detail = "Rate limit exceeded. Try again later.",
                Instance = context.HttpContext.Request.Path
            };
            await context.HttpContext.Response.WriteAsJsonAsync(problem, token);
        };

        options.AddPolicy("auth", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));

        // Global limiter: 100 requests/min per IP; preflight OPTIONS are exempt.
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        {
            if (httpContext.Request.Method.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
                return RateLimitPartition.GetNoLimiter("options");
            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 100,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
        });
    });

    // --- Health checks: /health is liveness, /health/ready also checks the DB.
    builder.Services.AddHealthChecks()
        .AddDbContextCheck<AppDbContext>("database");

    // --- API versioning: /api/v1/... is canonical; plain /api/... still
    // works and resolves to the default version (v1).
    builder.Services.AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1, 0);
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
        options.ApiVersionReader = new UrlSegmentApiVersionReader();
    }).AddMvc();

    // Enums travel as strings in JSON ("Percent", "Paid") — friendlier in
    // Swagger and for clients than magic numbers. Numbers still parse too.
    builder.Services.AddControllers()
        .AddJsonOptions(options =>
            options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "StoreManager API",
            Version = "v1",
            Description = "Store / order management backend: products, categories, customers, orders, JWT auth."
        });

        // NOTE: Swagger UI 5.17 (bundled with Swashbuckle 6.9) only accepts
        // openapi 3.0.0-3.0.3, but Microsoft.OpenApi emits 3.0.4, so the UI
        // shows "does not specify a valid version field" on a valid
        // document. The version string is written by the serializer, not
        // stored on the document, so it cannot be changed here — it is
        // rewritten to 3.0.1 by the middleware just before UseSwagger().
        // (PinOpenApiVersionFilter was removed: OpenApiDocument has no
        // settable version property in Microsoft.OpenApi 1.x.)

        // Swagger documents the plain /api/... routes (the demo URLs). The
        // versioned /api/v1/... routes work at runtime too; they are omitted
        // here because Asp.Versioning renders them with a literal
        // {version} placeholder and duplicate operation ids.
        options.DocInclusionPredicate((_, desc) =>
            desc.RelativePath is not null &&
            !desc.RelativePath.StartsWith("api/v{version}/", StringComparison.Ordinal));

        // "Authorize" button in Swagger UI: paste "Bearer <token>".
        options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Description = "JWT Authorization header using the Bearer scheme. Example: \"Bearer {token}\"",
            Name = "Authorization",
            In = ParameterLocation.Header,
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT"
        });
        options.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
                },
                Array.Empty<string>()
            }
        });
    });

    var app = builder.Build();

    app.UseMiddleware<ExceptionHandlingMiddleware>();
    app.UseMiddleware<SecurityHeadersMiddleware>();

    if (!app.Environment.IsDevelopment())
        app.UseHsts();

    // Structured request logging: method, path, status, elapsed.
    app.UseSerilogRequestLogging(options =>
    {
        options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
        {
            diagnosticContext.Set("User", httpContext.User.Identity?.Name ?? "anonymous");
            diagnosticContext.Set("Endpoint", httpContext.GetEndpoint()?.DisplayName ?? "-");
        };
    });

    app.UseCors("Default");
    app.UseRateLimiter();

    app.UseAuthentication();
    app.UseAuthorization();

    // Product images uploaded via POST /api/products/{id}/image are served
    // from /files/product-images/{file} (folder next to the exe).
    var imagesPath = builder.Configuration["Files:ProductImagesPath"] ?? "uploads/product-images";
    if (!Path.IsPathRooted(imagesPath))
        imagesPath = Path.Combine(AppContext.BaseDirectory, imagesPath);
    Directory.CreateDirectory(imagesPath);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(imagesPath),
        RequestPath = "/files/product-images"
    });

    // Hangfire dashboard (admin only; open in a browser with
    // ?access_token=<jwt>). In-memory storage: jobs do not survive a restart.
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = new[] { new HangfireAdminAuthorizationFilter() }
    });

    // Swagger is enabled in every environment for the demo.
    // Rewrites the OpenAPI version in the served swagger.json from 3.0.4
    // to 3.0.1: Swagger UI 5.17 only accepts 3.0.0-3.0.3 (its version
    // check rejects 3.0.4), so without this the UI shows "does not
    // specify a valid version field" even though the document is valid.
    // Only the version string is touched; the document is unchanged.
    app.Use(async (context, next) =>
    {
        if (!context.Request.Path.Equals("/swagger/v1/swagger.json", StringComparison.OrdinalIgnoreCase))
        {
            await next();
            return;
        }

        var originalBody = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        await next();
        buffer.Seek(0, SeekOrigin.Begin);
        var json = await new StreamReader(buffer).ReadToEndAsync();
        json = json.Replace("\"openapi\": \"3.0.4\"", "\"openapi\": \"3.0.1\"", StringComparison.Ordinal);
        var bytes = Encoding.UTF8.GetBytes(json);
        context.Response.Body = originalBody;
        context.Response.ContentLength = bytes.Length;
        await context.Response.Body.WriteAsync(bytes);
    });

    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "StoreManager API v1");
        options.RoutePrefix = "swagger";
    });

    static Task WriteHealthJson(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        var payload = new
        {
            status = report.Status.ToString(),
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                description = e.Value.Description
            })
        };
        return context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }

    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        Predicate = _ => false, // liveness only: "is the process up?"
        ResponseWriter = WriteHealthJson
    });
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = _ => true, // readiness: includes the database check
        ResponseWriter = WriteHealthJson
    });

    app.MapControllers();

    // Real-time notifications hub.
    app.MapHub<NotificationsHub>("/hubs/notifications");

    // On-demand maintenance run (Admin). The same job also runs nightly
    // via the Hangfire recurring schedule below.
    app.MapPost("/api/admin/jobs/run-cleanup", (IBackgroundJobClient jobs) =>
    {
        var jobId = jobs.Enqueue<MaintenanceJobs>(j => j.CleanupAsync());
        return Results.Accepted("/hangfire", new { jobId, job = "nightly-cleanup" });
    }).RequireAuthorization("AdminOnly");

    // Create the database (if missing) and seed demo data on first run.
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
        await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync();

        // Nightly maintenance: expired refresh tokens, old audit rows,
        // expired coupons (deactivated, never deleted).
        RecurringJob.AddOrUpdate<MaintenanceJobs>(
            "nightly-cleanup",
            job => job.CleanupAsync(),
            Cron.Daily);
    }

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "StoreManager failed to start");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}

// Exposed for WebApplicationFactory in the integration tests.
public partial class Program { }

/// <summary>Hangfire dashboard gate: only signed-in Admins may open /hangfire.</summary>
public sealed class HangfireAdminAuthorizationFilter : Hangfire.Dashboard.IDashboardAuthorizationFilter
{
    public bool Authorize(Hangfire.Dashboard.DashboardContext context)
        => context.GetHttpContext().User.IsInRole("Admin");
}
