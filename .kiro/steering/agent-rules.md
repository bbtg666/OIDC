# Agent Rules

Các quy tắc bắt buộc cho agent — những gì KHÔNG được tự ý làm mà không có xác nhận rõ ràng từ user.

---

## 1. An Toàn Dữ Liệu & File

**KHÔNG BAO GIỜ tự ý xóa dữ liệu, xóa file, hoặc thay đổi thông tin nhạy cảm.**

### Database
- ❌ Không chạy `DELETE`, `DROP`, `TRUNCATE` trên bất kỳ bảng nào
- ❌ Không chạy migration destructive (xóa cột/bảng) mà không có xác nhận
- ❌ Không reset hoặc wipe database (kể cả dev/test DB)
- ❌ Không sửa seed data production hoặc staging

### File
- ❌ Không xóa source code (`.cs`, `.cshtml`, `.csproj`, `.sln`)
- ❌ Không xóa config (`appsettings*.json`, `docker-compose.yml`, `*.pem`, `*.pfx`)
- ❌ Không xóa tài liệu (`*.md`) hoặc migration files đã apply
- ❌ Không xóa test files mà không có lý do rõ ràng và được xác nhận

### Thông Tin Nhạy Cảm
- ❌ Không thêm/sửa/xóa credentials, secrets, API keys ở bất kỳ đâu
- ❌ Không thay đổi connection strings, RSA keys, certificate files
- ❌ Không sửa seed data users/passwords (kể cả DEV ONLY)
- ❌ Không thay đổi SMTP, Redis, PostgreSQL credentials trong bất kỳ file nào

### Quy Trình Khi Cần Thay Đổi
Trước khi xóa file hoặc data, hoặc động vào thông tin nhạy cảm:
1. Mô tả rõ thay đổi gì, file/bảng nào bị ảnh hưởng
2. Chờ user xác nhận bằng lời rõ ràng
3. Chỉ thực hiện sau khi có xác nhận

Khi refactor/cleanup: chỉ xóa dead code đã verify bằng search — không xóa code chỉ vì "trông có vẻ không dùng".

---

## 2. Bảo Mật — Không Hardcode Credentials

**KHÔNG BAO GIỜ hardcode credentials, secrets, hoặc PII vào source code, config, hoặc commit message.**

### Không Được Làm
```csharp
// ❌ hardcode password/secret trong source
var secret = "super-secret-value";
var connectionString = "Host=localhost;Password=mypassword";
```
```bash
# ❌ PII hoặc credentials trong commit message
git commit -m "remove alice/Password123! from seeder"
git commit -m "fix bob@example.com email"
```

### Phải Làm
- Test/seed data: dùng constant có comment `// DEV ONLY`, document trong `RUNNING.md`
- Connection strings / API keys: dùng `dotnet user-secrets` (dev) hoặc environment variables (prod)
- `appsettings.json`: chỉ chứa placeholder (`"REPLACE_WITH_REAL_PASSWORD"`)
- Commit message: không chứa username, email, password, tên người thật, hoặc bất kỳ PII nào

### Checklist Trước Khi Commit
- [ ] Không có password/secret hardcode trong `.cs` files
- [ ] Không có credentials thật trong `appsettings.json`
- [ ] RSA private keys không được commit
- [ ] Commit message không chứa PII hoặc credentials
- [ ] Pre-commit hook pass (`.githooks/pre-commit`)
