# Dev Standards

Quy chuẩn bắt buộc về code, test, build, và tài liệu.

---

## 1. Coding Conventions

### Null Safety
- Dùng `string.IsNullOrEmpty()` / `string.IsNullOrWhiteSpace()` — không dùng `.Length > 0` trên string có thể null
- Dùng `?.` và `?? fallback` — không dùng `!` null-forgiving operator trừ khi có comment giải thích
- Collections: không bao giờ return `null` — return `[]` hoặc `Enumerable.Empty<T>()`
- Mọi bug null safety phát hiện ở runtime → bắt buộc thêm test case

### Guard Clauses — Fail Fast
Validate input ở đầu method:
```csharp
if (string.IsNullOrWhiteSpace(Username)) return BadRequest("Username is required");
```

### Exception Handling
- ❌ Không nuốt exception: `catch (Exception) { }`
- ✅ Catch có chủ đích, log đầy đủ context
- Non-critical path (audit log) không được block main flow

### Async/Await
- ❌ Không dùng `.Result` / `.Wait()` — deadlock risk
- ❌ Không dùng `async void` — dùng `async Task`

### Naming
| Loại | Convention | Ví dụ |
|---|---|---|
| Class, Interface, Method | PascalCase | `UserService`, `ITokenService` |
| Private field | `_camelCase` | `_sessionService` |
| Local variable, parameter | camelCase | `userId`, `clientId` |
| Async method | Suffix `Async` | `GetUserAsync` |
| Test method | `Method_Scenario_Expected` | `ValidateAsync_WrongPassword_ReturnsFalse` |

### Tổ Chức Code
- Mỗi class một file, tên file = tên class
- Method không dài hơn 50 dòng, class không dài hơn 300 dòng
- Không comment-out code — dùng git history
- Constructor injection, không dùng service locator

---

## 2. Testing

**Bất kỳ khi nào thêm mới, sửa đổi, hoặc xóa code — phải cập nhật tests tương ứng.**

### Khi Thêm Mới
| Thêm gì | Phải có |
|---|---|
| Service method mới | Unit test (happy path + error cases) |
| Razor Page mới | Unit test cho PageModel (GET + POST) |
| API endpoint mới | Integration test |
| Business rule tổng quát | Property test (FsCheck) |

### Khi Sửa Đổi
| Sửa gì | Phải làm |
|---|---|
| Logic service | Cập nhật unit test |
| API response format | Cập nhật integration test |
| Redirect flow | Cập nhật integration test |
| Error message | Cập nhật unit test assert |

### Khi Xóa
- Xóa feature → xóa tests tương ứng (không để dead test code)

### Cấu Trúc Tests
```
tests/
├── OidcIdp.UnitTests/
│   ├── <ServiceName>Tests.cs
│   ├── Properties/<Feature>PropertyTests.cs   # FsCheck
│   └── Helpers/RedisTestHelper.cs
└── OidcIdp.IntegrationTests/
    └── <FlowName>Tests.cs                     # Testcontainers
```

### Ưu Tiên
1. Unit tests — bắt buộc cho service logic
2. Integration tests — bắt buộc cho API endpoints và full flows
3. Property tests (FsCheck) — bắt buộc cho correctness properties (security, token, auth code)

### Không Được Phép
- Commit code mới mà không có test
- Để test cũ fail sau khi sửa code
- Viết test chỉ để pass mà không test đúng behavior

---

## 3. Build & Test Workflow

Chạy sau khi thay đổi bất kỳ file `src/**/*.cs`, `src/**/*.csproj`, hoặc `tests/OidcIdp.UnitTests/**/*.cs`:

```
1. dotnet build OidcIdp.sln
   → Fail: sửa ngay, chạy lại

2. dotnet test tests/OidcIdp.UnitTests --no-build
   → Fail: sửa root cause, chạy lại

3. Báo kết quả: ✅ Build OK · N tests passed
```

**Không cần chạy** khi chỉ thay đổi: `.md`, `.kiro/**`, `appsettings.json`, `docker-compose.yml`.

**Integration tests** (`dotnet test tests/OidcIdp.IntegrationTests`) chỉ chạy khi có thay đổi liên quan hoặc user yêu cầu — cần Docker đang chạy.

---

## 4. Cập Nhật Tài Liệu

Khi thay đổi business logic hoặc cấu hình, PHẢI cập nhật tài liệu liên quan:

| Loại thay đổi | Files cần cập nhật |
|---|---|
| Thêm/sửa API endpoint | `INTEGRATION.md` |
| Thêm/sửa Razor Page (URL mới) | `RUNNING.md`, `INTEGRATION.md` nếu liên quan OIDC |
| Thay đổi cách chạy / config key | `RUNNING.md` |
| Thêm/sửa scope OIDC | `INTEGRATION.md` |
| Thay đổi tech stack | `.kiro/steering/tech.md` |
| Thêm/sửa business requirement | `.kiro/specs/oidc-identity-provider/requirements.md` |
| Thay đổi architecture | `.kiro/specs/oidc-identity-provider/design.md` |
| Thêm/sửa error codes | `INTEGRATION.md` |

---

## Checklist Trước Khi Hoàn Thành Task

- [ ] Null safety: không có `.Length` trên nullable string, không có `!` không giải thích
- [ ] Không có `catch (Exception) { }`, không có `async void`
- [ ] Tests đã viết/cập nhật cho logic mới
- [ ] Build pass, unit tests pass
- [ ] Tài liệu liên quan đã cập nhật
