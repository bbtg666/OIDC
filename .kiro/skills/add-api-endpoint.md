# Skill: Add New API Endpoint

Dùng khi: "thêm endpoint mới", "tạo API X", "thêm route Y"

## Quy Trình

### 1. Xác định Controller phù hợp
- Endpoint liên quan đến auth flow → `AuthorizationController` hoặc `LoginController`
- Endpoint liên quan đến token → `TokenController`
- Endpoint liên quan đến user info → `UserInfoController`
- Endpoint mới hoàn toàn → tạo controller mới

### 2. Tạo Controller mới (nếu cần)
```
src/OidcIdp.Api/Controllers/<Feature>Controller.cs
```

Cấu trúc chuẩn:
```csharp
using Microsoft.AspNetCore.Mvc;

namespace OidcIdp.Api.Controllers;

[ApiController]
public class <Feature>Controller : ControllerBase
{
    // Inject services qua constructor
    
    [HttpGet("/path")]
    public async Task<IActionResult> MethodName(CancellationToken ct = default)
    {
        // Logic
    }
}
```

### 3. Chuẩn hóa Error Response
Luôn dùng OAuth 2.0 error format:
```csharp
return BadRequest(new { error = "error_code", error_description = "Human readable message" });
return Unauthorized(new { error = "invalid_token", error_description = "..." });
```

### 4. Cập nhật Discovery Document (nếu endpoint là OIDC standard)
Cập nhật `DiscoveryController` nếu endpoint mới cần được liệt kê trong `/.well-known/openid-configuration`

### 5. Viết Integration Tests (BẮT BUỘC)
```
tests/OidcIdp.IntegrationTests/<Feature>Tests.cs
```

Cấu trúc chuẩn:
```csharp
public class <Feature>Tests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = TestcontainersConfiguration.CreatePostgresBuilder().Build();
    private readonly RedisContainer _redis = TestcontainersConfiguration.CreateRedisBuilder().Build();
    private WebApplicationFactory<Program>? _factory;
    private HttpClient? _client;

    public async Task InitializeAsync() { /* setup */ }
    public async Task DisposeAsync() { /* teardown */ }

    [Fact]
    public async Task Endpoint_ValidRequest_ReturnsExpectedResponse() { }

    [Fact]
    public async Task Endpoint_InvalidRequest_ReturnsBadRequest() { }
}
```

### 6. Cập nhật INTEGRATION.md
Thêm endpoint mới vào bảng endpoints và ví dụ curl

## Checklist
- [ ] Controller/method tạo đúng route
- [ ] Error responses dùng OAuth 2.0 format
- [ ] Discovery document cập nhật nếu cần
- [ ] Integration tests viết (happy path + error cases)
- [ ] INTEGRATION.md cập nhật
- [ ] `dotnet build` không lỗi
- [ ] `dotnet test tests/OidcIdp.IntegrationTests` pass
