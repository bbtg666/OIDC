# Skill: Add New Service

Dùng khi: "thêm service mới", "tạo service X", "implement service Y"

## Quy Trình

### 1. Tạo Interface trong Domain
```
src/OidcIdp.Domain/Interfaces/I<ServiceName>.cs
```
- Định nghĩa tất cả public methods với async Task<T>
- Dùng CancellationToken ct = default cho mọi method
- Đặt trong namespace `OidcIdp.Domain.Interfaces`

### 2. Tạo Request/Result Models nếu cần
```
src/OidcIdp.Domain/Models/<ModelName>.cs
```
- Dùng C# record types
- Namespace `OidcIdp.Domain.Models`

### 3. Implement Service trong Infrastructure
```
src/OidcIdp.Infrastructure/Services/<ServiceName>.cs
```
- Implement interface từ Domain
- Inject dependencies qua constructor
- Namespace `OidcIdp.Infrastructure.Services`

### 4. Đăng ký DI trong Program.cs
```csharp
builder.Services.AddScoped<I<ServiceName>, <ServiceName>>();
```

### 5. Viết Unit Tests (BẮT BUỘC)
```
tests/OidcIdp.UnitTests/<ServiceName>Tests.cs
```
- Dùng in-memory DB (EF InMemory) hoặc RedisTestHelper
- Test cases: happy path, error cases, edge cases
- Mỗi test method: Arrange → Act → Assert

### 6. Viết Integration Tests nếu có API endpoint
```
tests/OidcIdp.IntegrationTests/<Feature>Tests.cs
```
- Dùng Testcontainers (PostgreSQL + Redis)
- Test end-to-end flow

### 7. Cập nhật tasks.md
- Đánh dấu [x] cho tasks đã hoàn thành

## Checklist
- [ ] Interface tạo trong Domain
- [ ] Implementation tạo trong Infrastructure  
- [ ] DI đăng ký trong Program.cs
- [ ] Unit tests viết và pass
- [ ] Integration tests viết nếu cần
- [ ] `dotnet build` không lỗi
- [ ] `dotnet test tests/OidcIdp.UnitTests` pass
