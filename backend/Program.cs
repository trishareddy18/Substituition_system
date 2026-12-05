using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SmartClassSubstitution.Api.Data;
using SmartClassSubstitution.Api.Hubs;
using SmartClassSubstitution.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 10 * 1024 * 1024; // 10 MB global limit
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSignalR();

var connStr = Environment.GetEnvironmentVariable("DB_CONNECTION_STRING")
              ?? builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connStr))
    throw new InvalidOperationException("Database connection string (DB_CONNECTION_STRING) is not configured.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(connStr, new MySqlServerVersion(new Version(8, 4, 0))));

var jwtKey = Environment.GetEnvironmentVariable("JWT_SECRET_KEY")
             ?? builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
    throw new InvalidOperationException("JWT signing key (JWT_SECRET_KEY) must be configured and at least 32 characters.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.Zero, // Immediate rejection on expiration
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/notifications"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            },
            OnForbidden = context =>
            {
                var audit = context.HttpContext.RequestServices.GetService<SecurityAuditLogger>();
                var uid = context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
                var role = context.HttpContext.User.FindFirstValue(ClaimTypes.Role);
                var ip = context.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                audit?.LogAuthorizationFailure(uid, role, context.HttpContext.Request.Path, context.HttpContext.Request.Method, ip);
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 180,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
});

var pythonBaseUrl = Environment.GetEnvironmentVariable("PYTHON_SERVICE_URL")
                    ?? builder.Configuration["PythonService:BaseUrl"]
                    ?? "http://127.0.0.1:8000";

builder.Services.AddHttpClient<PythonEngineClient>(client =>
{
    client.BaseAddress = new Uri(pythonBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
});

builder.Services.AddSingleton<LoginRateLimitService>();
builder.Services.AddSingleton<SecurityAuditLogger>();
builder.Services.AddScoped<SignalRDispatchService>();
builder.Services.AddScoped<AnalyticsService>();
builder.Services.AddHostedService<FallbackMonitorService>();

var envOrigins = Environment.GetEnvironmentVariable("ALLOWED_ORIGINS");
var allowedOrigins = !string.IsNullOrWhiteSpace(envOrigins)
    ? envOrigins.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    : builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? new[] { "http://127.0.0.1:5200", "http://localhost:5200" };

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

// Safe global exception handler: never leak stack traces or DB details
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var feature = context.Features.Get<IExceptionHandlerFeature>();
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("GlobalException");
        var err = feature?.Error;
        if (err != null)
            logger.LogError(err, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);

        if (err is HttpRequestException || err is TaskCanceledException)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { message = "Substitution engine service is temporarily unavailable. Please try again." });
            return;
        }

        if (err is MySqlConnector.MySqlException || err?.InnerException is MySqlConnector.MySqlException)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { message = "Database service is temporarily unavailable. Please try again." });
            return;
        }

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new { message = "An unexpected internal error occurred." });
    });
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else if (app.Environment.IsProduction())
{
    app.UseHsts();
    if (string.Equals(Environment.GetEnvironmentVariable("ENABLE_HTTPS_REDIRECT"), "true", StringComparison.OrdinalIgnoreCase))
    {
        app.UseHttpsRedirection();
    }
}

app.UseCors("AllowFrontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<NotificationHub>("/hubs/notifications");

app.MapGet("/health/live", () => Results.Ok(new { status = "healthy", service = "dotnet_api" }));

app.MapGet("/health", async (AppDbContext db, IHttpClientFactory httpFactory) =>
{
    bool dbOk = false;
    bool pyOk = false;
    try { dbOk = await db.Database.CanConnectAsync(); } catch { }
    try
    {
        var client = httpFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(3);
        var pyResp = await client.GetAsync($"{pythonBaseUrl.TrimEnd('/')}/health");
        pyOk = pyResp.IsSuccessStatusCode;
    }
    catch { }

    var status = dbOk ? "healthy" : "degraded";
    var payload = new { status, service = "dotnet_api", database = dbOk ? "connected" : "unreachable", pythonEngine = pyOk ? "connected" : "unreachable" };
    return dbOk ? Results.Ok(payload) : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
});

app.Run();
