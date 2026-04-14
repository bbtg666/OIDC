# Security Policy — No Hardcoded Credentials

## Quy Tắc Bắt Buộc

**KHÔNG BAO GIỜ hardcode credentials, secrets, hoặc thông tin nhạy cảm vào source code.**

---

## Những Gì KHÔNG Được Làm

```csharp
// ❌ SAI — hardcode password trong source
var passwordHash = BCrypt.HashPassword("Password123!");
var secret = "super-secret-value-for-testing";
var connectionString = "Host=localhost;Password=mypassword";
```

```json
// ❌ SAI — credentials trong appsettings.json committed lên git
{
  "Smtp": { "Password": "real-smtp-password" }
}
```

## Những Gì PHẢI Làm

### 1. Test Data / Seed Data
Dùng placeholder rõ ràng và document trong README:
```csharp
// ✅ ĐÚNG — seed data dùng constant có tên rõ ràng
private const string DefaultTestPassword = "Password123!"; // DEV ONLY — xem RUNNING.md
BCrypt.HashPassword(DefaultTestPassword)
```

Hoặc đọc từ config:
```csharp
// ✅ ĐÚNG — đọc từ environment variable
var seedPassword = configuration["Seed:DefaultPassword"] ?? throw new InvalidOperationException(
    "Seed:DefaultPassword must be set. See RUNNING.md for setup instructions.");
```

### 2. Connection Strings / API Keys
Dùng environment variables hoặc user secrets:
```bash
# Development — dùng dotnet user-secrets
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;..."
dotnet user-secrets set "Smtp:Password" "your-smtp-password"

# Production — dùng environment variables
export ConnectionStrings__DefaultConnection="Host=prod-server;..."
```

### 3. appsettings.json
Chỉ chứa placeholder, KHÔNG chứa giá trị thật:
```json
{
  "Smtp": {
    "Host": "smtp.example.com",
    "Password": "REPLACE_WITH_REAL_PASSWORD"
  }
}
```

### 4. .gitignore
Đảm bảo các file sau KHÔNG được commit:
```
appsettings.Production.json
appsettings.Secrets.json
*.pfx
*.pem (private keys)
secrets.json
```

---

## Khi Thêm Code Mới

Trước khi commit, kiểm tra:
- [ ] Không có password/secret nào hardcode trong `.cs` files
- [ ] Không có credentials thật trong `appsettings.json`
- [ ] RSA private keys không được commit (chỉ `keys/` folder trong dev)
- [ ] Test data dùng placeholder rõ ràng với comment "DEV ONLY"
- [ ] Mọi secret production đều đọc từ environment variables

---

## Trường Hợp Ngoại Lệ Được Phép

Chỉ trong **test files** và **seed data** với điều kiện:
1. Có comment rõ ràng `// DEV ONLY` hoặc `// TEST ONLY`
2. Password là dummy không dùng trong production
3. Được document trong RUNNING.md

Ví dụ được phép:
```csharp
// DEV ONLY — seed data for local development. See RUNNING.md
private const string DevSeedPassword = "Password123!";
```
