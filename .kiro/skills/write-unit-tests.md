# Skill: Write Unit Tests

Dùng khi: "viết unit test cho X", "thêm test cho service Y", "test coverage cho Z"

## Cấu Trúc File Test

```
tests/OidcIdp.UnitTests/<ServiceName>Tests.cs
```

## Template Chuẩn

```csharp
using Microsoft.EntityFrameworkCore;
using Moq;
using OidcIdp.Infrastructure.Data;
using OidcIdp.Infrastructure.Services;
using OidcIdp.UnitTests.Helpers;

namespace OidcIdp.UnitTests;

public class <ServiceName>Tests
{
    // Helper: tạo in-memory DB
    private static OidcDbContext CreateInMemoryDb(string dbName)
    {
        var options = new DbContextOptionsBuilder<OidcDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new OidcDbContext(options);
    }

    [Fact]
    public async Task MethodName_WhenCondition_ShouldExpectedBehavior()
    {
        // Arrange
        using var db = CreateInMemoryDb(nameof(MethodName_WhenCondition_ShouldExpectedBehavior));
        var service = new <ServiceName>(db, ...);
        // Setup test data

        // Act
        var result = await service.MethodAsync(...);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(expected, result.Property);
    }
}
```

## Naming Convention cho Test Methods

```
<MethodName>_<Condition>_<ExpectedBehavior>

Ví dụ:
- ValidateAsync_CorrectCredentials_ReturnsSuccess
- RegisterAsync_DuplicateUsername_ThrowsException
- GetProfileAsync_UserNotFound_ReturnsNull
- ResetPasswordAsync_ExpiredToken_ReturnsFalse
```

## Mock Redis (dùng RedisTestHelper)

```csharp
var redis = RedisTestHelper.CreateFakeMultiplexer();
var service = new ServiceWithRedis(db, redis);
```

## Mock Services với Moq

```csharp
var mockEmailService = new Mock<IEmailService>();
mockEmailService
    .Setup(s => s.SendPasswordResetEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
    .Returns(Task.CompletedTask);

var service = new PasswordResetService(db, mockEmailService.Object);
```

## Test Cases Bắt Buộc cho Mỗi Service Method

| Loại | Test cases |
|---|---|
| Happy path | Input hợp lệ → kết quả đúng |
| Not found | Entity không tồn tại → null hoặc exception |
| Validation | Input không hợp lệ → exception với message đúng |
| Duplicate | Tạo duplicate → exception |
| Expired | Token/session hết hạn → false/null |
| Unauthorized | Không có quyền → exception hoặc false |

## Property Tests (FsCheck) — khi nào dùng

Dùng FsCheck khi rule có tính tổng quát:
- "Với bất kỳ input hợp lệ nào, kết quả phải thỏa mãn property X"
- Security properties (token uniqueness, lockout, etc.)

```csharp
[Property(MaxTest = 100)]
public bool PropertyName(NonEmptyString input)
{
    // Test property với random input
    return condition;
}
```

## Checklist
- [ ] Mỗi public method có ít nhất 1 happy path test
- [ ] Mỗi error case có test riêng
- [ ] Test names mô tả rõ condition và expected behavior
- [ ] Không dùng shared state giữa tests (mỗi test dùng DB name riêng)
- [ ] `dotnet test tests/OidcIdp.UnitTests` pass
