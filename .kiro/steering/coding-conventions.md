# Coding Conventions & Quality Policy

## Mục Tiêu

Ngăn chặn runtime exceptions, đảm bảo code an toàn, dễ đọc, và nhất quán trong toàn dự án.

---

## 1. Null Safety — BẮT BUỘC

### Quy Tắc Cốt Lõi

**Không bao giờ để NullReferenceException hoặc bất kỳ unhandled exception nào xảy ra ở runtime.**
Nếu có exception runtime → Unit Test hoặc Integration Test đang thiếu case.

### Kiểm Tra Null Đúng Cách

```csharp
// ❌ SAI — crash nếu ClientId là null
if (ClientId.Length > 0) { ... }
obj.Property.SubProperty.Value

// ✅ ĐÚNG
if (!string.IsNullOrEmpty(ClientId)) { ... }
obj?.Property?.SubProperty?.Value
```

### String Properties

- Luôn dùng `string.IsNullOrEmpty()` hoặc `string.IsNullOrWhiteSpace()` thay vì `.Length > 0`
- Không gọi method trực tiếp trên string có thể null mà không kiểm tra trước
- Dùng `?? string.Empty` hoặc `?? "default"` khi cần fallback

```csharp
// ❌ SAI
var len = input.Length;
var upper = input.ToUpper();

// ✅ ĐÚNG
var len = input?.Length ?? 0;
var upper = input?.ToUpper() ?? string.Empty;
// Hoặc tốt hơn: guard clause ở đầu method
if (string.IsNullOrEmpty(input)) return BadRequest("input required");
```

### Nullable Reference Types

- Dự án bật `<Nullable>enable</Nullable>` — tuân thủ compiler warnings
- Không dùng `!` (null-forgiving operator) trừ khi có lý do rõ ràng và comment giải thích
- Khai báo rõ ràng: `string?` cho nullable, `string` cho non-nullable

```csharp
// ❌ SAI — che giấu vấn đề
var result = GetUser()!.Name;

// ✅ ĐÚNG
var user = GetUser();
if (user is null) return NotFound();
var result = user.Name;
```

### Collections

- Không bao giờ return `null` từ method trả về collection — return `[]` hoặc `Enumerable.Empty<T>()`
- Kiểm tra `collection?.Any()` thay vì `collection.Count > 0` khi collection có thể null

```csharp
// ❌ SAI
public IEnumerable<User> GetUsers() => null;

// ✅ ĐÚNG
public IEnumerable<User> GetUsers() => [];
```

---

## 2. Guard Clauses — Fail Fast

Validate input ở đầu method, không để logic sai lan sâu vào code:

```csharp
// ✅ ĐÚNG — guard clauses trước, logic sau
public async Task<IActionResult> OnPostAsync(CancellationToken ct)
{
    if (string.IsNullOrWhiteSpace(Username))
        return BadRequest("Username is required");
    
    if (string.IsNullOrWhiteSpace(Password))
        return BadRequest("Password is required");

    // ... logic chính
}
```

---

## 3. Exception Handling

### Không Được Phép

```csharp
// ❌ SAI — nuốt exception, che giấu lỗi
try { ... }
catch (Exception) { }

// ❌ SAI — catch quá rộng mà không log
try { ... }
catch (Exception ex) { return null; }
```

### Được Phép

```csharp
// ✅ ĐÚNG — catch có chủ đích, log đầy đủ
try { ... }
catch (SpecificException ex)
{
    _logger.LogError(ex, "Context: {Detail}", detail);
    return StatusCode(500, "Internal error");
}

// ✅ ĐÚNG — non-critical path (ví dụ audit log) không block main flow
try { await _auditLogger.LogAsync(...); }
catch (Exception ex)
{
    // Audit log failure must not block user flow
    _logger.LogWarning(ex, "Audit log failed for event {EventType}", eventType);
}
```

---

## 4. Async/Await

```csharp
// ❌ SAI — deadlock risk
var result = asyncMethod().Result;
asyncMethod().Wait();

// ✅ ĐÚNG
var result = await asyncMethod();

// ❌ SAI — async void (không catch được exception)
public async void HandleEvent() { ... }

// ✅ ĐÚNG
public async Task HandleEventAsync() { ... }
```

---

## 5. Naming Conventions

| Loại | Convention | Ví dụ |
|---|---|---|
| Class, Interface, Method | PascalCase | `UserService`, `ITokenService`, `ValidateAsync` |
| Private field | `_camelCase` | `_sessionService` |
| Local variable, parameter | camelCase | `userId`, `clientId` |
| Constant | PascalCase hoặc UPPER_SNAKE | `SessionCookieName`, `MAX_RETRY` |
| Async method | Suffix `Async` | `GetUserAsync`, `CreateSessionAsync` |
| Test method | `MethodName_Scenario_ExpectedResult` | `ValidateAsync_WrongPassword_ReturnsFalse` |

---

## 6. Code Tổ Chức

- Mỗi class một file, tên file = tên class
- Không để method dài hơn 50 dòng — tách thành private helpers
- Không để class dài hơn 300 dòng — tách thành partial hoặc service riêng
- Xóa code không dùng (dead code, unused imports, placeholder files)
- Không comment-out code — dùng git history thay thế

---

## 7. Dependency Injection

```csharp
// ❌ SAI — service locator pattern
var service = HttpContext.RequestServices.GetService<IUserService>();

// ✅ ĐÚNG — constructor injection
public class MyController(IUserService userService)
{
    private readonly IUserService _userService = userService;
}
```

---

## 8. Checklist Trước Khi Hoàn Thành Task

- [ ] Không có `.Length` trên string có thể null — dùng `IsNullOrEmpty`
- [ ] Không có `!` null-forgiving operator không có comment giải thích
- [ ] Không có `catch (Exception) { }` nuốt exception
- [ ] Không có `async void` method
- [ ] Không có dead code, placeholder files, unused imports
- [ ] Tất cả public method có guard clause cho invalid input
- [ ] Collections không return null

---

## 9. Áp Dụng Cho Tests

Mọi bug null safety phát hiện ở runtime → **bắt buộc thêm test case** cho scenario đó:

```csharp
// Ví dụ: phát hiện crash khi ClientId null → thêm test
[Fact]
public async Task OnPostAsync_NullClientId_DoesNotThrow()
{
    // Arrange: ClientId = null
    // Act + Assert: không throw exception
}
```

Xem thêm: `testing-policy.md`
