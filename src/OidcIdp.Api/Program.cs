using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using OidcIdp.Domain.Interfaces;
using OidcIdp.Infrastructure.Crypto;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// ── Controllers + Razor Pages ────────────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddRazorPages();
builder.Services.AddEndpointsApiExplorer();

// ── Database (PostgreSQL via EF Core) ────────────────────────────────────────
builder.Services.AddDbContext<OidcDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// ── Redis ─────────────────────────────────────────────────────────────────────
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(
        builder.Configuration.GetConnectionString("Redis") ?? "localhost:6379"));

// ── RSA Key Provider (singleton — key loaded once) ───────────────────────────
builder.Services.AddSingleton<RsaKeyProvider>(_ =>
    RsaKeyProvider.FromConfiguration(
        builder.Configuration["RsaKey:PrivateKeyPath"],
        builder.Configuration["RsaKey:PublicKeyPath"]));

// ── JWKS Provider (singleton) ─────────────────────────────────────────────────
builder.Services.AddSingleton<JwksProvider>();

// ── Domain Services ───────────────────────────────────────────────────────────
builder.Services.AddScoped<IClientRegistry, ClientRegistry>();
builder.Services.AddScoped<ICredentialValidator, CredentialValidator>();
builder.Services.AddScoped<ISessionService, SessionService>();
builder.Services.AddScoped<IConsentService, ConsentService>();
builder.Services.AddScoped<IAuditLogger, AuditLogger>();

// TokenService needs the issuer string from config
builder.Services.AddScoped<ITokenService>(sp =>
{
    var rsaKeyProvider = sp.GetRequiredService<RsaKeyProvider>();
    var redis = sp.GetRequiredService<IConnectionMultiplexer>();
    var issuer = builder.Configuration["Jwt:Issuer"] ?? "https://localhost:5001";
    return new TokenService(rsaKeyProvider, redis, issuer);
});

builder.Services.AddScoped<IAuthorizationService, AuthorizationService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IRegistrationService, RegistrationService>();
builder.Services.AddScoped<IPasswordResetService, PasswordResetService>();
builder.Services.AddScoped<IEmailService, EmailService>();

// ── Session (Redis-backed for ConsentContext storage) ─────────────────────────
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("Redis") ?? "localhost:6379";
    options.InstanceName = "oidc_session:";
});
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(10);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.Name = "oidc_consent_session";
});

// ── Rate Limiting (sliding window) ───────────────────────────────────────────
var permitLimit = builder.Configuration.GetValue<int>("RateLimiting:PermitLimit", 100);
var windowSeconds = builder.Configuration.GetValue<int>("RateLimiting:WindowSeconds", 60);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, _) =>
    {
        context.HttpContext.Response.Headers.Append("Retry-After", windowSeconds.ToString());
        await context.HttpContext.Response.WriteAsJsonAsync(new
        {
            error = "too_many_requests",
            error_description = "Rate limit exceeded. Please try again later."
        });
    };

    options.AddSlidingWindowLimiter("global", limiterOptions =>
    {
        limiterOptions.PermitLimit = permitLimit;
        limiterOptions.Window = TimeSpan.FromSeconds(windowSeconds);
        limiterOptions.SegmentsPerWindow = 4;
        limiterOptions.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiterOptions.QueueLimit = 0;
    });

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(windowSeconds),
                SegmentsPerWindow = 4,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            }));
});

// ── HSTS ─────────────────────────────────────────────────────────────────────
builder.Services.AddHsts(options =>
{
    options.Preload = true;
    options.IncludeSubDomains = true;
    options.MaxAge = TimeSpan.FromDays(365);
});

// ── Kestrel TLS 1.2+ ─────────────────────────────────────────────────────────
builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.ConfigureHttpsDefaults(httpsOptions =>
    {
        httpsOptions.SslProtocols = System.Security.Authentication.SslProtocols.Tls12
                                  | System.Security.Authentication.SslProtocols.Tls13;
    });
});

// ─────────────────────────────────────────────────────────────────────────────
var app = builder.Build();

// ── Global Exception Handler (no stack trace in response) ────────────────────
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        context.Response.StatusCode = 500;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            error = "server_error",
            error_description = "An unexpected error occurred"
        });
    });
});

// ── Security Middleware ───────────────────────────────────────────────────────
app.UseHttpsRedirection();
app.UseHsts();
app.UseRateLimiter();

// ── Routing & Controllers ─────────────────────────────────────────────────────
app.UseStaticFiles();
app.UseAuthorization();
app.UseSession();
app.MapControllers();
app.MapRazorPages();

// ── Dev-only: Seed endpoint ───────────────────────────────────────────────────
if (app.Environment.IsDevelopment())
{
    app.MapGet("/dev/seed", async (OidcDbContext db, IConfiguration config) =>
    {
        await DatabaseSeeder.SeedAsync(db, config);
        return Results.Ok(new { message = "Seed data applied successfully." });
    });
}

// ── Convenience redirects ─────────────────────────────────────────────────────
// / → /Login (root goes to login page)
app.MapGet("/", () => Results.Redirect("/Login"));
// /admin → /Admin/Users (short URL for admin panel)
app.MapGet("/admin", () => Results.Redirect("/Admin/Users"));

app.Run();

// Make Program accessible for integration tests
public partial class Program { }
