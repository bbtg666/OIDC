# Skill: Write Integration Tests

Dùng khi: "viết integration test cho X", "thêm IT test cho flow Y", "test end-to-end Z"

## Cấu Trúc File

```
tests/OidcIdp.IntegrationTests/<FlowName>Tests.cs
```

## Template Chuẩn

```csharp
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OidcIdp.Infrastructure.Data;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace OidcIdp.IntegrationTests;

public class <FlowName>Tests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private RedisContainer? _redis;
    private WebApplicationFactory<Program>? _factory;
    private HttpClient? _client;

    public async Task InitializeAsync()
    {
        _postgres = TestcontainersConfiguration.CreatePostgresBuilder().Build();
        _redis = TestcontainersConfiguration.CreateRedisBuilder().Build();

        await _postgres.StartAsync();
        await _redis.StartAsync();

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    // Override DbContext
                    var dbDescriptor = services.SingleOrDefault(d =>
                        d.ServiceType == typeof(DbContextOptions<OidcDbContext>));
                    if (dbDescriptor != null) services.Remove(dbDescriptor);
                    services.AddDbContext<OidcDbContext>(options =>
                        options.UseNpgsql(_postgres!.GetConnectionString()));

                    // Override Redis
                    var redisDescriptor = services.SingleOrDefault(d =>
                        d.ServiceType == typeof(StackExchange.Redis.IConnectionMultiplexer));
                    if (redisDescriptor != null) services.Remove(redisDescriptor);
                    services.AddSingleton<StackExchange.Redis.IConnectionMultiplexer>(_ =>
                        StackExchange.Redis.ConnectionMultiplexer.Connect(_redis!.GetConnectionString()));
                });
                builder.UseSetting("Jwt:Issuer", "https://localhost");
            });

        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // Migrate + seed
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OidcDbContext>();
        await db.Database.MigrateAsync();
        await DatabaseSeeder.SeedAsync(db);
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_factory != null) await _factory.DisposeAsync();
        if (_postgres != null) await _postgres.DisposeAsync();
        if (_redis != null) await _redis.DisposeAsync();
    }

    [Fact]
    public async Task Flow_HappyPath_ReturnsExpectedResult()
    {
        // Arrange + Act + Assert
        var response = await _client!.GetAsync("/endpoint");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
```

## Test Cases Bắt Buộc

| Flow | Test cases |
|---|---|
| API endpoint | HTTP 200 happy path, HTTP 400 invalid input, HTTP 401 unauthorized |
| Auth flow | Full flow end-to-end, invalid credentials, expired token |
| CRUD | Create thành công, Read đúng data, Update thành công, Delete thành công |
| Redirect flow | Đúng redirect URL, đúng query params |

## Mock Services trong Integration Tests

Khi cần mock một service (ví dụ EmailService):
```csharp
builder.ConfigureServices(services =>
{
    var emailDescriptor = services.SingleOrDefault(d =>
        d.ServiceType == typeof(IEmailService));
    if (emailDescriptor != null) services.Remove(emailDescriptor);

    var mockEmail = new Mock<IEmailService>();
    mockEmail.Setup(s => s.SendPasswordResetEmailAsync(
        It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
        .Returns(Task.CompletedTask);
    services.AddSingleton(mockEmail.Object);
});
```

## Parse Redirect URL

```csharp
var location = response.Headers.Location!.ToString();
var uri = new Uri(location);
var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query);
var code = query["code"].FirstOrDefault();
```

## Checklist
- [ ] IAsyncLifetime implemented đúng (start/stop containers)
- [ ] DbContext và Redis được override trong test
- [ ] DatabaseSeeder.SeedAsync được gọi sau MigrateAsync
- [ ] AllowAutoRedirect = false nếu test redirect flows
- [ ] Happy path test
- [ ] Error case tests
- [ ] `dotnet test tests/OidcIdp.IntegrationTests` pass (yêu cầu Docker)
