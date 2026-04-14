# Skill: Run Tests

Dùng khi: "chạy tests", "kiểm tra tests pass không", "run all tests"

## Lệnh Chạy Tests

```bash
# Unit tests + property tests (không cần Docker, ~80s)
dotnet test tests/OidcIdp.UnitTests

# Integration tests (cần Docker Desktop đang chạy)
dotnet test tests/OidcIdp.IntegrationTests

# Toàn bộ solution
dotnet test OidcIdp.sln

# Chạy với output chi tiết
dotnet test tests/OidcIdp.UnitTests --logger "console;verbosity=detailed"

# Chạy test cụ thể theo tên
dotnet test tests/OidcIdp.UnitTests --filter "FullyQualifiedName~TokenServiceTests"

# Chạy test cụ thể theo class
dotnet test tests/OidcIdp.UnitTests --filter "ClassName=OidcIdp.UnitTests.TokenServiceTests"
```

## Kết Quả Mong Đợi

| Test suite | Số tests | Thời gian |
|---|---|---|
| OidcIdp.UnitTests | 75+ | ~80s (FsCheck iterations) |
| OidcIdp.IntegrationTests | 12+ | ~60s (Testcontainers startup) |

## Khi Tests Fail

### Build error trước khi chạy test
```bash
dotnet build OidcIdp.sln
# Xem lỗi compile, sửa trước khi chạy test
```

### Unit test fail
1. Đọc error message và stack trace
2. Kiểm tra test dùng đúng DB name (mỗi test phải có DB name riêng)
3. Kiểm tra mock setup đúng overload của Redis methods

### Integration test fail với "Connection refused"
- Docker Desktop chưa chạy → mở Docker Desktop
- Testcontainers không tìm được Docker socket:
  ```bash
  export DOCKER_HOST="unix://$HOME/.docker/run/docker.sock"
  dotnet test tests/OidcIdp.IntegrationTests
  ```

### FsCheck property test fail
- Xem counterexample trong output
- FsCheck sẽ shrink input để tìm minimal failing case
- Fix logic trong service, không fix test

## Checklist Trước Khi Push Code
- [ ] `dotnet build OidcIdp.sln` — 0 errors, 0 warnings
- [ ] `dotnet test tests/OidcIdp.UnitTests` — tất cả pass
- [ ] `dotnet test tests/OidcIdp.IntegrationTests` — tất cả pass (nếu Docker available)
