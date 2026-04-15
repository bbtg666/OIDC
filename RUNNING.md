# Hướng Dẫn Chạy OIDC Identity Provider

## Yêu Cầu Hệ Thống

| Công cụ | Phiên bản tối thiểu | Ghi chú |
|---|---|---|
| .NET SDK | 9.0 | [Tải tại đây](https://dotnet.microsoft.com/download) |
| Docker Desktop | 4.x | Cần cho PostgreSQL, Redis, và integration tests |
| Git | Bất kỳ | |

```bash
dotnet --version   # >= 9.0
docker --version   # >= 20.x
```

---

## Cách 1: Chạy Nhanh Bằng Docker Compose (Khuyến nghị)

```bash
docker compose up --build
```

API + UI chạy tại: `http://localhost:8080`

```bash
# Dừng
docker compose down

# Dừng và xóa dữ liệu
docker compose down -v
```

---

## Cách 2: Chạy Local (Development)

### Bước 1 — Khởi động PostgreSQL và Redis

```bash
docker compose up postgres redis -d
```

### Bước 2 — Tạo RSA key pair (chỉ cần làm 1 lần)

```bash
mkdir -p src/OidcIdp.Api/keys

openssl genrsa -out src/OidcIdp.Api/keys/private.pem 2048
openssl rsa -in src/OidcIdp.Api/keys/private.pem \
            -pubout -out src/OidcIdp.Api/keys/public.pem
```

> Nếu bỏ qua, ứng dụng tự sinh ephemeral key (key mất khi restart).

### Bước 3 — Cài EF CLI và apply migrations

```bash
# Cài EF CLI (chỉ cần 1 lần)
dotnet tool install --global dotnet-ef
export PATH="$PATH:$HOME/.dotnet/tools"

# Apply migrations
dotnet ef database update \
  --project src/OidcIdp.Infrastructure \
  --startup-project src/OidcIdp.Api
```

### Bước 4 — Chạy API

```bash
dotnet run --project src/OidcIdp.Api --urls "http://localhost:5100"
```

### Bước 5 — Seed dữ liệu test

```bash
curl http://localhost:5100/dev/seed
```

---

## Cấu Hình (`appsettings.json`)

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=oidcidp;Username=oidcidp;Password=oidcidp_password",
    "Redis": "localhost:6379"
  },
  "Jwt": {
    "Issuer": "https://localhost:5001",
    "AccessTokenTtlSeconds": 3600,
    "RefreshTokenTtlSeconds": 2592000,
    "AuthorizationCodeTtlMinutes": 10,
    "SessionTtlHours": 8
  },
  "RateLimiting": {
    "PermitLimit": 100,
    "WindowSeconds": 60
  },
  "RsaKey": {
    "PrivateKeyPath": "keys/private.pem",
    "PublicKeyPath": "keys/public.pem"
  }
}
```

Override bằng environment variables (dùng `__` thay `:`):
```bash
export Jwt__Issuer="https://my-domain.com"
```

---

## Dữ Liệu Test Mặc Định

Tất cả seed values (username, email, tên, password, client info) đều đọc từ config — **không hardcode bất kỳ thông tin nào trong source code**.

### Cấu hình cho local dev

Giá trị dev generic được đặt sẵn trong `appsettings.Development.json` (không dùng tên người thật, không dùng production):

| Config Key | Giá trị dev mặc định |
|---|---|
| `Seed:DefaultUserPassword` | `Password123!` |
| `Seed:ConfidentialClientSecret` | `dev-confidential-secret` |
| `Seed:AdminUser:Username` | `dev-admin` |
| `Seed:AdminUser:Email` | `dev-admin@localhost` |
| `Seed:RegularUser:Username` | `dev-user` |
| `Seed:RegularUser:Email` | `dev-user@localhost` |
| `Seed:ConfidentialClient:ClientId` | `confidential-client` |
| `Seed:PublicClient:ClientId` | `public-spa-client` |

Để override bằng `dotnet user-secrets` (khuyến nghị):

```bash
cd src/OidcIdp.Api
dotnet user-secrets set "Seed:DefaultUserPassword" "MyPassword!"
dotnet user-secrets set "Seed:ConfidentialClientSecret" "my-client-secret"
dotnet user-secrets set "Seed:AdminUser:Username" "myadmin"
dotnet user-secrets set "Seed:AdminUser:Email" "admin@mycompany.com"
dotnet user-secrets set "Seed:AdminUser:GivenName" "My"
dotnet user-secrets set "Seed:AdminUser:FamilyName" "Admin"
dotnet user-secrets set "Seed:RegularUser:Username" "myuser"
dotnet user-secrets set "Seed:RegularUser:Email" "user@mycompany.com"
```

### Cấu hình cho production / Docker

Dùng environment variables:

```bash
export Seed__DefaultUserPassword="strong-production-password"
export Seed__ConfidentialClientSecret="strong-production-secret"
export Seed__AdminUser__Username="prod-admin"
export Seed__AdminUser__Email="admin@mycompany.com"
export Seed__AdminUser__GivenName="[given-name]"
export Seed__AdminUser__FamilyName="[family-name]"
export Seed__RegularUser__Username="prod-user"
export Seed__RegularUser__Email="user@mycompany.com"
```

### Users được seed

| Role | Username | Email |
|---|---|---|
| admin | Giá trị `Seed:AdminUser:Username` | Giá trị `Seed:AdminUser:Email` |
| user | Giá trị `Seed:RegularUser:Username` | Giá trị `Seed:RegularUser:Email` |

Password của cả hai là giá trị `Seed:DefaultUserPassword`.

### Clients được seed

| Client ID | Type | Secret | Consent |
|---|---|---|---|
| Giá trị `Seed:ConfidentialClient:ClientId` | confidential | Giá trị `Seed:ConfidentialClientSecret` | First-party (bỏ qua consent) |
| Giá trị `Seed:PublicClient:ClientId` | public | _(không có)_ | Third-party (yêu cầu consent) |

---

## Các Endpoint

### UI Pages

| URL | Mô tả |
|---|---|
| `http://localhost:5100/` | Redirect về `/Login` |
| `http://localhost:5100/Login` | Trang đăng nhập (direct hoặc OIDC flow) |
| `http://localhost:5100/Consent` | Màn hình xin cấp phép (third-party apps) |
| `http://localhost:5100/Register` | Đăng ký tài khoản mới |
| `http://localhost:5100/ForgotPassword` | Quên mật khẩu |
| `http://localhost:5100/ResetPassword` | Đặt lại mật khẩu (từ link email) |
| `http://localhost:5100/Profile` | Thông tin cá nhân (sau khi đăng nhập) |
| `http://localhost:5100/Account` | Dashboard session (legacy) |
| `http://localhost:5100/admin` | Redirect về `/Admin/Users` |
| `http://localhost:5100/Admin/Users` | Quản lý users (chỉ role admin) |
| `http://localhost:5100/Admin/Clients` | Quản lý clients (chỉ role admin) |

### API Endpoints

| Endpoint | Method | Mô tả |
|---|---|---|
| `/.well-known/openid-configuration` | GET | OIDC Discovery |
| `/.well-known/jwks.json` | GET | JSON Web Key Set |
| `/oauth2/authorize` | GET | Authorization endpoint |
| `/oauth2/token` | POST | Token endpoint |
| `/oauth2/userinfo` | GET | UserInfo endpoint |
| `/oauth2/revoke` | POST | Thu hồi token |
| `/oauth2/register` | POST | Đăng ký client |
| `/oauth2/logout` | POST | Đăng xuất toàn cục |
| `/dev/seed` | GET | Seed test data (dev only) |

---

## Hai Luồng Đăng Nhập

### Luồng 1 — Đăng nhập trực tiếp (Login Portal)

```
1. Mở: http://localhost:5100/Login
2. Nhập: <Seed:AdminUser:Username> / <Seed:DefaultUserPassword>
3. → Redirect về /Account (dashboard)
4. Sau đó khi mở App A → App redirect về /oauth2/authorize
5. → IdP check cookie → có session → redirect về App A ngay (không hỏi lại)
```

### Luồng 2 — App redirect trước (OIDC Flow)

```
1. App redirect → /oauth2/authorize?client_id=...&redirect_uri=...
2. → IdP redirect → /Login?client_id=...&redirect_uri=...
3. User đăng nhập → tạo session + issue code
4. → Redirect về App callback URL với ?code=...&state=...
5. App đổi code lấy tokens qua POST /oauth2/token
```

---

## Test Nhanh Bằng curl

```bash
BASE=http://localhost:5100

# 1. Seed data
curl $BASE/dev/seed

# 2. Đăng ký client mới
curl -X POST $BASE/oauth2/register \
  -H "Content-Type: application/json" \
  -d '{"clientName":"My App","redirectUris":["http://localhost:3000/callback"],"clientType":"public","allowedScopes":["openid","profile","email"]}'

# 3. Tạo PKCE
CODE_VERIFIER=$(openssl rand -base64 32 | tr -d '=+/' | cut -c1-43)
CODE_CHALLENGE=$(echo -n "$CODE_VERIFIER" | openssl dgst -sha256 -binary | openssl base64 | tr -d '=' | tr '+/' '-_')

# 4. Login (lấy code từ Location header) — thay YOUR_USERNAME và YOUR_PASSWORD bằng giá trị Seed config
curl -X POST $BASE/oauth2/authorize/login \
  -H "Content-Type: application/x-www-form-urlencoded" \
  -d "username=YOUR_USERNAME&password=YOUR_PASSWORD&client_id=public-spa-client&redirect_uri=http://localhost:3000/callback&scope=openid+profile&state=xyz&code_challenge=$CODE_CHALLENGE&code_challenge_method=S256" \
  -v 2>&1 | grep "Location:"

# 5. Đổi code lấy tokens
curl -X POST $BASE/oauth2/token \
  -H "Content-Type: application/x-www-form-urlencoded" \
  -d "grant_type=authorization_code&code=<CODE>&code_verifier=$CODE_VERIFIER&redirect_uri=http://localhost:3000/callback&client_id=public-spa-client"

# 6. Gọi UserInfo
curl $BASE/oauth2/userinfo \
  -H "Authorization: Bearer <ACCESS_TOKEN>"
```

---

## Chạy Tests

```bash
# Unit tests + property tests (219 tests, ~80s)
dotnet test tests/OidcIdp.UnitTests

# Integration tests (yêu cầu Docker)
dotnet test tests/OidcIdp.IntegrationTests

# Toàn bộ
dotnet test
```

---

## Xử Lý Sự Cố

| Lỗi | Nguyên nhân | Giải pháp |
|---|---|---|
| `Failed to connect to database` | PostgreSQL chưa chạy | `docker compose up postgres -d` |
| `No connection is available` | Redis chưa chạy | `docker compose up redis -d` |
| `Could not find file 'keys/private.pem'` | Chưa tạo RSA key | Xem Bước 2 |
| `server_error` khi login | Xem log API | `dotnet run` output |
| Port đã bị chiếm | Process cũ còn chạy | `pkill -f OidcIdp.Api` |

```bash
# Reset toàn bộ
docker compose down -v && docker compose up --build
```

---

## Cấu Trúc Thư Mục

```
/
├── src/
│   ├── OidcIdp.Api/
│   │   ├── Controllers/        # 9 API controllers
│   │   ├── Pages/              # Razor Pages UI
│   │   │   ├── Login.cshtml    # Trang đăng nhập
│   │   │   ├── Account.cshtml  # Dashboard
│   │   │   └── Shared/         # Layout
│   │   ├── keys/               # RSA key pair
│   │   ├── Dockerfile
│   │   ├── Program.cs
│   │   └── appsettings.json
│   ├── OidcIdp.Domain/
│   │   ├── Models/             # Record types
│   │   └── Interfaces/         # Service contracts
│   └── OidcIdp.Infrastructure/
│       ├── Crypto/             # RSA, JWKS
│       ├── Data/               # EF Core, Migrations, Seeder
│       └── Services/           # Implementations
├── tests/
│   ├── OidcIdp.UnitTests/      # 75 tests
│   └── OidcIdp.IntegrationTests/
├── RUNNING.md                  # File này
├── INTEGRATION.md              # Hướng dẫn tích hợp
├── docker-compose.yml
└── OidcIdp.sln
```
