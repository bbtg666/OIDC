# Project Structure

## Top-Level Layout

```
/
├── OidcIdp.sln                        # Solution file
├── docker-compose.yml                 # PostgreSQL 16 + Redis 7 + API service
├── RUNNING.md                         # Hướng dẫn chạy project
├── INTEGRATION.md                     # Hướng dẫn tích hợp cho app bên ngoài
├── src/
│   ├── OidcIdp.Api/                   # ASP.NET Core Web API + Razor Pages UI
│   ├── OidcIdp.Domain/                # Domain models, interfaces, value objects
│   └── OidcIdp.Infrastructure/        # EF Core, Redis, crypto implementations
└── tests/
    ├── OidcIdp.UnitTests/             # xUnit + FsCheck property-based tests
    └── OidcIdp.IntegrationTests/      # xUnit + Testcontainers integration tests
```

## Project Responsibilities

### `OidcIdp.Api`
- ASP.NET Core Web API + Razor Pages (UI)
- **Controllers** (JSON API): AuthorizationController, LoginController, TokenController, UserInfoController, RevocationController, ClientRegistrationController, LogoutController, DiscoveryController, JwksController
- **Razor Pages** (UI):
  - `Pages/Login.cshtml` — Đăng nhập (direct + OIDC flow)
  - `Pages/Profile.cshtml` — Thông tin cá nhân + cập nhật
  - `Pages/Register.cshtml` — Đăng ký tài khoản mới
  - `Pages/ForgotPassword.cshtml` — Nhập email reset mật khẩu
  - `Pages/ResetPassword.cshtml` — Đặt mật khẩu mới
  - `Pages/Admin/Users.cshtml` — Quản lý users (chỉ admin)
  - `Pages/Admin/Clients.cshtml` — Quản lý clients (chỉ admin)
  - `Pages/Shared/_Layout.cshtml` — Layout chung (Tailwind CSS dark theme)
  - `Pages/Admin/_AdminLayout.cshtml` — Layout admin với sidebar
- **Middleware**: rate limiting, HTTPS, HSTS, global exception handler, role-based page authorization
- `Program.cs` — DI wiring, middleware pipeline, dev seed endpoint (`/dev/seed`)
- `appsettings.json` — connection strings, JWT config, rate limit, SMTP config

### `OidcIdp.Domain`
- Pure C# class library — không có external dependencies
- `Models/` — record types: `IdTokenClaims`, `TokenSet`, `AuthorizationRequest`, `OidcClient`, `Session`, `TokenIssuanceContext`, `PkcePair`, `AuditEvent`, `TokenRequest`, `TokenResponse`, `ClientRegistrationRequest`, `ClientRegistrationResponse`, `CredentialValidationResult`, `LockStatus`, `ConsentCheckResult`
- `Interfaces/` — service contracts: `IAuthorizationService`, `ITokenService`, `ISessionService`, `IClientRegistry`, `ICredentialValidator`, `IConsentService`, `IAuditLogger`

### `OidcIdp.Infrastructure`
- EF Core `DbContext` (`OidcDbContext`) trong `Data/`
- EF Core migrations trong `Data/Migrations/`
- `Data/DatabaseSeeder.cs` — seed test data (alice=admin, bob=user, 2 clients, roles)
- Redis-backed implementations: `SessionService`, `TokenService`
- RSA key management: `Crypto/RsaKeyProvider.cs`
- JWKS serialization: `Crypto/JwksProvider.cs`
- Concrete service implementations: `ClientRegistry`, `CredentialValidator`, `ConsentService`, `AuditLogger`, `AuthorizationService`, `UserService`, `RegistrationService`, `PasswordResetService`, `EmailService`

### `OidcIdp.UnitTests`
- Unit tests: `ClientRegistryTests`, `CredentialValidatorTests`, `SessionServiceTests`, `ConsentServiceTests`, `TokenServiceTests`, `AuthorizationServiceTests`, `AuditLoggerTests`, `LogoutTests`
- Property-based tests trong `Properties/`:
  - `ClientPropertyTests` — Properties 1-4
  - `CredentialPropertyTests` — Property 5
  - `SessionPropertyTests` — Properties 6-7
  - `ConsentPropertyTests` — Properties 21-23
  - `TokenPropertyTests` — Properties 12-15, 18
  - `AuthCodePropertyTests` — Properties 9-11
  - `SecurityPropertyTests` — Properties 8, 16-17, 19-20, 24-26
- `Helpers/RedisTestHelper.cs` — Mock Redis factory

### `OidcIdp.IntegrationTests`
- `FullFlowTests.cs` — end-to-end authorization code + PKCE flow
- `DiscoveryEndpointTests.cs` — OIDC discovery endpoint
- `JwksEndpointTests.cs` — JWKS endpoint + token verification
- `ClientRegistrationApiTests.cs` — client registration API
- `TestcontainersConfiguration.cs` — Docker socket auto-detection (macOS/Linux)

## Naming Conventions
- Files: PascalCase matching the primary type
- Interfaces: `I` prefix (e.g., `ITokenService`)
- Test files: `<Subject>Tests.cs`
- Property test files: `<Feature>PropertyTests.cs`
- Razor Pages: `<PageName>.cshtml` + `<PageName>.cshtml.cs`

## Architecture
Layer-based:
- `Api` → `Domain` + `Infrastructure`
- `Infrastructure` → `Domain`
- `Domain` không phụ thuộc layer nào khác

## UI Flow
```
Direct login:
  User → GET /Login → POST /Login → GET /Profile

OIDC flow (từ app ngoài):
  App → GET /oauth2/authorize → GET /Login?client_id=...
      → POST /Login → redirect → App callback URL (KHÔNG qua /Profile)

Đăng ký:
  GET /Register → POST /Register → GET /Login?registered=true

Quên mật khẩu:
  GET /ForgotPassword → POST /ForgotPassword → Email sent
  → User click link → GET /ResetPassword?token=...
  → POST /ResetPassword → GET /Login?reset=true

Admin:
  GET /Admin/Users  → quản lý users (chỉ role admin)
  GET /Admin/Clients → quản lý clients (chỉ role admin)
```
