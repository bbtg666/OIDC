# Implementation Plan: OIDC Identity Provider

## Overview

Triển khai OIDC Identity Provider tuân thủ chuẩn OpenID Connect Core 1.0 và OAuth 2.0 bằng C# 12 / .NET 9 (ASP.NET Core). Kế hoạch được chia thành các bước tăng dần: thiết lập hạ tầng → domain services → API endpoints → bảo mật → kiểm thử tích hợp → UI Layer (Razor Pages).

## Tasks

- [x] 1. Thiết lập cấu trúc dự án và hạ tầng cơ sở
  - Tạo solution với các project: `OidcIdp.Api`, `OidcIdp.Domain`, `OidcIdp.Infrastructure`, `OidcIdp.UnitTests`, `OidcIdp.IntegrationTests`
  - Thêm các NuGet packages: `Microsoft.IdentityModel.Tokens`, `System.IdentityModel.Tokens.Jwt`, EF Core 8, StackExchange.Redis, FsCheck.Xunit, xUnit, Moq, Testcontainers.PostgreSql, Testcontainers.Redis, Microsoft.AspNetCore.Mvc.Testing
  - Tạo `docker-compose.yml` với PostgreSQL 16 và Redis 7
  - Cấu hình `appsettings.json` với connection strings, JWT issuer, token TTLs, rate limit thresholds
  - _Requirements: 2.2, 4.3, 9.2_

- [x] 2. Định nghĩa domain models và interfaces
  - [x] 2.1 Tạo C# record types: `IdTokenClaims`, `TokenSet`, `AuthorizationRequest`, `OidcClient`, `Session`, `TokenIssuanceContext`, `PkcePair`, `AuditEvent`
    - Đặt trong `OidcIdp.Domain/Models/`
    - _Requirements: 4.1, 4.2, 3.1_
  - [x] 2.2 Định nghĩa các interfaces: `IAuthorizationService`, `ITokenService`, `ISessionService`, `IClientRegistry`, `ICredentialValidator`, `IConsentService`, `IAuditLogger`
    - Đặt trong `OidcIdp.Domain/Interfaces/`
    - _Requirements: 1.1, 2.1, 3.1, 4.1, 5.1, 6.1, 9.1_
  - [x] 2.3 Định nghĩa các result/response types: `AuthorizationRequestResult`, `TokenResponse`, `ClientRegistrationRequest`, `ClientRegistrationResponse`, `CredentialValidationResult`, `LockStatus`, `ConsentCheckResult`
    - _Requirements: 1.4, 2.2, 8.1_

- [x] 3. Thiết lập PostgreSQL schema và EF Core
  - [x] 3.1 Tạo EF Core `DbContext` (`OidcDbContext`) với DbSets cho `users`, `clients`, `consents`, `audit_logs`, `failed_login_attempts`
    - Đặt trong `OidcIdp.Infrastructure/Data/`
    - _Requirements: 1.1, 2.1, 8.3, 9.1_
  - [x] 3.2 Viết EF Core migrations tạo đầy đủ 5 bảng theo schema trong design (bao gồm indexes trên `audit_logs` và `failed_login_attempts`)
    - _Requirements: 1.1, 2.2, 9.1_
  - [x] 3.3 Tạo `DatabaseSeeder` để seed dữ liệu test (ít nhất 1 confidential client, 1 public client, 2 users)
    - _Requirements: 1.5_

- [x] 4. Triển khai RSA Key Management và JWT infrastructure
  - [x] 4.1 Tạo `RsaKeyProvider` load RSA key pair từ file hoặc environment variable; expose `SigningCredentials` và `JsonWebKeySet`
    - Đặt trong `OidcIdp.Infrastructure/Crypto/`
    - _Requirements: 4.1, 4.6_
  - [x] 4.2 Tạo `JwksProvider` serialize public key thành JWKS format (`/.well-known/jwks.json`)
    - _Requirements: 4.6, 4.7_

- [x] 5. Triển khai ClientRegistry
  - [x] 5.1 Implement `ClientRegistry` với EF Core: `RegisterClientAsync`, `GetClientAsync`, `ValidateClientSecretAsync`, `IsRedirectUriAllowed`
    - Sinh `client_id` bằng `Guid.NewGuid()`, sinh `client_secret` ngẫu nhiên >= 32 ký tự bằng `RandomNumberGenerator`
    - Hash `client_secret` bằng BCrypt trước khi lưu
    - _Requirements: 1.1, 1.2, 1.3, 1.5_
  - [x] 5.2 Viết property test cho Property 1: Tính duy nhất của Client ID
    - **Property 1: Client ID Uniqueness**
    - **Validates: Requirements 1.1**
  - [x] 5.3 Viết property test cho Property 2: Độ dài Client Secret
    - **Property 2: Client Secret Length**
    - **Validates: Requirements 1.2**
  - [x] 5.4 Viết property test cho Property 3: Whitelist Redirect URI
    - **Property 3: Redirect URI Whitelist**
    - **Validates: Requirements 1.3, 9.4**
  - [x] 5.5 Viết property test cho Property 4: Validation trường bắt buộc khi đăng ký
    - **Property 4: Required Field Validation**
    - **Validates: Requirements 1.4**
  - [x] 5.6 Viết unit tests cho `ClientRegistry`: đăng ký thành công, thiếu `redirect_uris`, thiếu `client_name`, `IsRedirectUriAllowed` với URI không hợp lệ
    - _Requirements: 1.1, 1.2, 1.3, 1.4_

- [x] 6. Triển khai CredentialValidator và account lockout
  - [x] 6.1 Implement `CredentialValidator` với BCrypt password verification, ghi `failed_login_attempts` vào PostgreSQL, đọc lockout state từ Redis key `lockout:{username}`
    - _Requirements: 2.1, 2.2, 2.5_
  - [x] 6.2 Viết property test cho Property 5: Lockout sau nhiều lần đăng nhập thất bại
    - **Property 5: Account Lockout After Failed Attempts**
    - **Validates: Requirements 2.2**
  - [x] 6.3 Viết unit tests cho `CredentialValidator`: đăng nhập thành công, sai password, tài khoản bị khóa, unlock sau 15 phút
    - _Requirements: 2.1, 2.2_

- [x] 7. Triển khai SessionService
  - [x] 7.1 Implement `SessionService` với Redis: `CreateSessionAsync` (TTL 8 giờ, key `session:{sessionId}`), `GetActiveSessionAsync`, `InvalidateSessionAsync`, `InvalidateAllUserSessionsAsync`
    - _Requirements: 2.3, 2.4, 6.4_
  - [x] 7.2 Viết property test cho Property 6: Session TTL sau xác thực thành công
    - **Property 6: Session TTL**
    - **Validates: Requirements 2.3**
  - [x] 7.3 Viết property test cho Property 7: SSO — phiên hợp lệ cho phép truy cập không cần xác thực lại
    - **Property 7: SSO Valid Session**
    - **Validates: Requirements 2.4**
  - [x] 7.4 Viết unit tests cho `SessionService`: tạo session, lấy session hợp lệ, session hết hạn, global logout
    - _Requirements: 2.3, 2.4, 6.4_

- [x] 8. Triển khai ConsentService
  - [x] 8.1 Implement `ConsentService` với EF Core: `CheckConsentAsync` (kiểm tra bảng `consents`, trả về scopes cần consent mới), `SaveConsentAsync`
    - Logic incremental consent: chỉ yêu cầu consent cho scopes chưa được đồng ý
    - _Requirements: 8.1, 8.3, 8.4_
  - [x] 8.2 Viết property test cho Property 21: Consent Enforcement
    - **Property 21: Consent Enforcement**
    - **Validates: Requirements 8.1**
  - [x] 8.3 Viết property test cho Property 22: Consent Persistence (Idempotence)
    - **Property 22: Consent Persistence**
    - **Validates: Requirements 8.3**
  - [x] 8.4 Viết property test cho Property 23: Incremental Consent
    - **Property 23: Incremental Consent**
    - **Validates: Requirements 8.4**
  - [x] 8.5 Viết unit tests cho `ConsentService`: chưa có consent, đã có consent, consent một phần, từ chối consent
    - _Requirements: 8.1, 8.2, 8.3, 8.4_

- [x] 9. Triển khai TokenService
  - [x] 9.1 Implement `IssueTokenSetAsync`: tạo Access Token (JWT RS256, TTL 3600s), ID Token (JWT RS256 với claims `iss`, `sub`, `aud`, `exp`, `iat`, `nonce`), Refresh Token (opaque, lưu Redis)
    - _Requirements: 4.1, 4.2, 4.3_
  - [x] 9.2 Implement `ValidateAccessTokenAsync`: xác minh chữ ký RS256, kiểm tra `exp`, kiểm tra blacklist Redis (`revoked:{jti}`)
    - _Requirements: 4.7, 6.3_
  - [x] 9.3 Implement `RefreshTokensAsync`: xác minh refresh token, phát hành token set mới, thu hồi refresh token cũ (rotation)
    - _Requirements: 4.4, 4.5_
  - [x] 9.4 Implement `RevokeTokenAsync` và `IsTokenRevokedAsync`: ghi `revoked:{jti}` vào Redis với TTL bằng thời gian còn lại của token; cascade revoke access tokens khi revoke refresh token
    - _Requirements: 6.1, 6.2_
  - [x] 9.5 Viết property test cho Property 12: ID Token Format và Required Claims
    - **Property 12: ID Token Format and Required Claims**
    - **Validates: Requirements 4.1, 4.2**
  - [x] 9.6 Viết property test cho Property 13: Access Token TTL
    - **Property 13: Access Token TTL**
    - **Validates: Requirements 4.3**
  - [x] 9.7 Viết property test cho Property 14: Token Round-Trip JWKS Verification
    - **Property 14: Token Round-Trip JWKS Verification**
    - **Validates: Requirements 4.7, 4.1, 4.2**
  - [x] 9.8 Viết property test cho Property 15: Refresh Token Rotation
    - **Property 15: Refresh Token Rotation**
    - **Validates: Requirements 4.4**
  - [x] 9.9 Viết property test cho Property 18: Token Revocation Cascade
    - **Property 18: Token Revocation Cascade**
    - **Validates: Requirements 6.1, 6.2**
  - [x] 9.10 Viết unit tests cho `TokenService`: cấp phát token, validate token hợp lệ, validate token hết hạn, validate token bị revoke, refresh rotation, revoke idempotent
    - _Requirements: 4.1, 4.2, 4.3, 4.4, 4.5, 6.1, 6.2_

- [x] 10. Checkpoint — Đảm bảo tất cả unit tests và property tests pass
  - Chạy `dotnet test OidcIdp.UnitTests` và xác nhận tất cả tests pass. Hỏi người dùng nếu có vấn đề phát sinh.

- [x] 11. Triển khai AuthorizationService
  - [x] 11.1 Implement `ValidateAuthorizationRequestAsync`: kiểm tra `client_id`, `redirect_uri` (whitelist), `response_type`, `scope`, `code_challenge_method`
    - _Requirements: 3.1, 1.3, 9.4_
  - [x] 11.2 Implement `IssueAuthorizationCodeAsync`: sinh code ngẫu nhiên, lưu Redis hash `authcode:{code}` với TTL 10 phút, bao gồm `codeChallenge`, `codeChallengeMethod`, `nonce`, `redirectUri`
    - _Requirements: 3.2_
  - [x] 11.3 Implement `ExchangeCodeForTokensAsync`: đọc code từ Redis, xác minh PKCE (`BASE64URL(SHA256(code_verifier)) == code_challenge`), xác minh `redirect_uri` binding, xóa code khỏi Redis, phát hiện code reuse và cascade revoke
    - _Requirements: 3.3, 3.4, 3.5, 3.6, 3.7_
  - [x] 11.4 Viết property test cho Property 9: Authorization Code One-Time Use và Code Reuse Detection
    - **Property 9: Authorization Code One-Time Use and Reuse Detection**
    - **Validates: Requirements 3.2, 3.4**
  - [x] 11.5 Viết property test cho Property 10: PKCE Verification
    - **Property 10: PKCE Verification**
    - **Validates: Requirements 3.5, 3.6**
  - [x] 11.6 Viết property test cho Property 11: Redirect URI Binding
    - **Property 11: Redirect URI Binding**
    - **Validates: Requirements 3.7**
  - [x] 11.7 Viết unit tests cho `AuthorizationService`: request hợp lệ, redirect_uri không hợp lệ, PKCE mismatch, code reuse, code hết hạn
    - _Requirements: 3.1, 3.2, 3.4, 3.5, 3.6, 3.7_

- [x] 12. Triển khai AuditLogger
  - [x] 12.1 Implement `AuditLogger` ghi `AuditEvent` vào bảng `audit_logs` (PostgreSQL) bất đồng bộ; inject vào tất cả services liên quan
    - _Requirements: 9.1_
  - [x] 12.2 Viết property test cho Property 24: Audit Log Completeness
    - **Property 24: Audit Log Completeness**
    - **Validates: Requirements 9.1**
  - [x] 12.3 Viết unit tests cho `AuditLogger`: ghi log đăng nhập thành công, thất bại, cấp phát token, thu hồi token, đăng xuất
    - _Requirements: 9.1_

- [x] 13. Triển khai API Endpoints — Authorization và Token
  - [x] 13.1 Tạo `AuthorizationController` với `GET /oauth2/authorize`: parse params, gọi `ValidateAuthorizationRequestAsync`, kiểm tra session SSO, render login page hoặc redirect
    - _Requirements: 3.1, 2.4_
  - [x] 13.2 Tạo `LoginController` với `POST /oauth2/authorize/login`: gọi `CredentialValidator`, xử lý MFA nếu bật, gọi `ConsentService`, phát hành authorization code, redirect về `redirect_uri?code=...&state=...`
    - Trả về `state` không thay đổi trong response
    - _Requirements: 2.1, 2.5, 2.6, 8.1, 8.2, 9.3_
  - [x] 13.3 Tạo `TokenController` với `POST /oauth2/token`: xử lý `grant_type=authorization_code` (gọi `ExchangeCodeForTokensAsync`) và `grant_type=refresh_token` (gọi `RefreshTokensAsync`)
    - _Requirements: 3.3, 4.4_
  - [x] 13.4 Viết property test cho Property 8: MFA Enforcement
    - **Property 8: MFA Enforcement**
    - **Validates: Requirements 2.6**
  - [x] 13.5 Viết property test cho Property 25: State Parameter Round-Trip (CSRF Protection)
    - **Property 25: State Parameter Round-Trip**
    - **Validates: Requirements 9.3**

- [x] 14. Triển khai API Endpoints — UserInfo, Revocation, Registration
  - [x] 14.1 Tạo `UserInfoController` với `GET /oauth2/userinfo`: xác thực Bearer token, gọi `ValidateAccessTokenAsync`, map scopes → claims (`profile` → name/given_name/family_name/picture/updated_at; `email` → email/email_verified), trả về `sub` khớp ID Token
    - _Requirements: 5.1, 5.2, 5.3, 5.4, 5.5_
  - [x] 14.2 Tạo `RevocationController` với `POST /oauth2/revoke`: gọi `RevokeTokenAsync`, trả về HTTP 200 kể cả khi token đã bị revoke (idempotent per RFC 7009)
    - _Requirements: 6.1, 6.2, 6.3_
  - [x] 14.3 Tạo `ClientRegistrationController` với `POST /oauth2/register`: gọi `ClientRegistry.RegisterClientAsync`, trả về `client_id`, `client_secret` (chỉ lần đầu)
    - _Requirements: 1.1, 1.2, 1.3, 1.4, 1.5, 1.6_
  - [x] 14.4 Viết property test cho Property 16: Scope-Claim Mapping tại UserInfo Endpoint
    - **Property 16: Scope-Claim Mapping at UserInfo Endpoint**
    - **Validates: Requirements 5.1, 5.3, 5.4, 5.5**
  - [x] 14.5 Viết property test cho Property 17: Từ chối token không hợp lệ tại UserInfo
    - **Property 17: Invalid Token Rejection at UserInfo**
    - **Validates: Requirements 5.2, 6.3**

- [x] 15. Triển khai Discovery và JWKS Endpoints
  - [x] 15.1 Tạo `DiscoveryController` với `GET /.well-known/openid-configuration`: trả về JSON với tất cả required fields (`issuer`, `authorization_endpoint`, `token_endpoint`, `jwks_uri`, `response_types_supported`, `subject_types_supported`, `id_token_signing_alg_values_supported`) và `Content-Type: application/json`
    - _Requirements: 7.1, 7.2, 7.3_
  - [x] 15.2 Tạo `JwksController` với `GET /.well-known/jwks.json`: trả về JWKS từ `JwksProvider`
    - _Requirements: 4.6_
  - [x] 15.3 Viết property test cho Property 20: Discovery Endpoint Consistency
    - **Property 20: Discovery Endpoint Consistency**
    - **Validates: Requirements 7.4**

- [x] 16. Triển khai bảo mật: Rate Limiting và HTTPS enforcement
  - [x] 16.1 Thêm ASP.NET Core Rate Limiting middleware (sliding window) đọc config từ `appsettings.json`; trả về HTTP 429 với `Retry-After` header khi vượt ngưỡng
    - _Requirements: 9.5_
  - [x] 16.2 Cấu hình HTTPS redirection và HSTS trong `Program.cs`; đảm bảo TLS 1.2+ trong Docker/Kestrel config
    - _Requirements: 9.2_
  - [x] 16.3 Thêm global exception handler middleware (không lộ stack trace, trả về `{"error":"server_error","error_description":"An unexpected error occurred"}`)
    - _Requirements: 9.2_
  - [x] 16.4 Viết property test cho Property 26: Rate Limiting Enforcement
    - **Property 26: Rate Limiting Enforcement**
    - **Validates: Requirements 9.5**

- [x] 17. Triển khai Global Logout
  - [x] 17.1 Tạo `LogoutController` với `POST /oauth2/logout`: gọi `SessionService.InvalidateAllUserSessionsAsync`, revoke tất cả active tokens của user, ghi audit log `logout`
    - _Requirements: 6.4_
  - [x] 17.2 Viết property test cho Property 19: Global Logout vô hiệu hóa tất cả sessions
    - **Property 19: Global Logout Invalidates All Sessions**
    - **Validates: Requirements 6.4**
  - [x] 17.3 Viết unit tests cho logout flow: single session, multiple sessions, session đã hết hạn
    - _Requirements: 6.4_

- [x] 18. Checkpoint — Đảm bảo tất cả unit tests và property tests pass
  - Chạy `dotnet test OidcIdp.UnitTests` và xác nhận tất cả tests pass. Hỏi người dùng nếu có vấn đề phát sinh.

- [x] 19. Viết Integration Tests
  - [x] 19.1 Tạo `FullFlowTests` với Testcontainers (PostgreSQL + Redis): test end-to-end Authorization Code + PKCE flow — register client → authorize → login → exchange code → verify ID Token với JWKS → call UserInfo
    - _Requirements: 3.1, 3.2, 3.3, 3.5, 4.1, 4.7, 5.1_
  - [x] 19.2 Viết integration tests cho `DiscoveryEndpointTests`: kiểm tra tất cả required fields, `Content-Type`, HTTP 200, và tất cả listed endpoints thực sự tồn tại
    - _Requirements: 7.1, 7.2, 7.3, 7.4_
  - [x] 19.3 Viết integration tests cho `JwksEndpointTests`: kiểm tra JWKS format, public key có thể dùng để verify token
    - _Requirements: 4.6, 4.7_
  - [x] 19.4 Viết integration tests cho `ClientRegistrationApiTests`: đăng ký thành công, thiếu trường bắt buộc, duplicate client
    - _Requirements: 1.1, 1.4, 1.6_

- [x] 20. Wiring và cấu hình Dependency Injection
  - [x] 20.1 Đăng ký tất cả services vào DI container trong `Program.cs`: `IAuthorizationService`, `ITokenService`, `ISessionService`, `IClientRegistry`, `ICredentialValidator`, `IConsentService`, `IAuditLogger`, `RsaKeyProvider`, `JwksProvider`
    - _Requirements: 1.1, 2.1, 3.1, 4.1, 5.1, 6.1, 8.1, 9.1_
  - [x] 20.2 Cấu hình EF Core với PostgreSQL connection string, Redis connection, và Kestrel HTTPS trong `Program.cs`
    - _Requirements: 9.2_
  - [x] 20.3 Cập nhật `docker-compose.yml` để wire API service với PostgreSQL và Redis, bao gồm health checks và migration on startup
    - _Requirements: 9.2_

- [x] 21. Final Checkpoint — Đảm bảo tất cả tests pass
  - Chạy `dotnet test` cho toàn bộ solution. Xác nhận tất cả unit tests, property tests, và integration tests pass. Hỏi người dùng nếu có vấn đề phát sinh.

## Notes

- Tasks đánh dấu `*` là optional và có thể bỏ qua để triển khai MVP nhanh hơn
- Mỗi task tham chiếu đến requirements cụ thể để đảm bảo traceability
- Property tests sử dụng FsCheck với tối thiểu 100 iterations mỗi property
- Checkpoints đảm bảo kiểm tra tăng dần sau mỗi nhóm tính năng lớn
- Tất cả 26 correctness properties trong design đều được cover bởi property test tasks tương ứng
- Tasks 22.x là UI Layer bổ sung sau khi hoàn thành core API — không ảnh hưởng đến các tests hiện có
- Runtime thực tế: .NET 9 (không phải .NET 8 như ban đầu dự kiến) — tất cả packages vẫn dùng version 8.x để tương thích

---

## Tasks Bổ Sung (UI Layer)

- [x] 22. Thêm Razor Pages UI cho Login Portal

  - [x] 22.1 Cấu hình Razor Pages trong `Program.cs`: `AddRazorPages()`, `MapRazorPages()`, `UseStaticFiles()`
    - _Requirements: 10.1_

  - [x] 22.2 Tạo `Pages/Shared/_Layout.cshtml` với Tailwind CSS CDN, dark gradient background
    - _Requirements: 10.1_

  - [x] 22.3 Tạo `Pages/Login.cshtml` + `Pages/Login.cshtml.cs`:
    - Hỗ trợ Direct Login mode (không có OIDC params) → redirect về `/Account`
    - Hỗ trợ OIDC Flow mode (có `client_id` + `redirect_uri`) → redirect về app callback
    - SSO check: nếu đã có session hợp lệ → skip login
    - Hiển thị tên client khi trong OIDC flow
    - Error message khi sai credentials hoặc account locked
    - _Requirements: 10.1, 10.2, 10.3, 10.4, 10.5_

  - [x] 22.4 Tạo `Pages/Account.cshtml` + `Pages/Account.cshtml.cs`:
    - Hiển thị session info (User ID, Session ID, expiry, scopes)
    - Nút đăng xuất toàn cục (gọi `InvalidateAllUserSessionsAsync`)
    - Redirect về `/Login` nếu không có session
    - _Requirements: 10.6_

  - [x] 22.5 Thêm dev-only seed endpoint `GET /dev/seed` trong `Program.cs`
    - Gọi `DatabaseSeeder.SeedAsync` để seed test data
    - Chỉ available trong `Development` environment

  - [x] 22.6 Cập nhật `AuthorizationController` redirect về `/Login` (Razor Page) thay vì `/login` (API endpoint cũ)
    - _Requirements: 10.3_


---

## Tasks v2 — Profile, Admin, Register, Password Reset

- [x] 23. Database Schema — RBAC và Password Reset
  - [x] 23.1 Tạo EF Core entities: `RoleEntity`, `UserRoleEntity`, `PasswordResetEntity`
    - Đặt trong `OidcIdp.Infrastructure/Data/Entities/`
    - _Requirements: 12.1, 14.1_
  - [x] 23.2 Cập nhật `OidcDbContext`: thêm `DbSet<RoleEntity>`, `DbSet<UserRoleEntity>`, `DbSet<PasswordResetEntity>`; cấu hình relationships và indexes
    - _Requirements: 12.1, 14.1_
  - [x] 23.3 Tạo EF Core migration mới cho 3 bảng: `roles`, `user_roles`, `password_resets`
    - _Requirements: 12.1, 14.1_
  - [x] 23.4 Cập nhật `DatabaseSeeder`: seed roles mặc định (`admin`, `user`), gán role `admin` cho user `alice`, role `user` cho `bob`
    - _Requirements: 12.2_

- [x] 24. Domain Interfaces và Models Mới
  - [x] 24.1 Tạo request/result models: `UserProfileResult`, `UpdateProfileRequest`, `UserListItem`, `RegisterRequest`, `RegistrationResult`, `ResetPasswordResult`
    - Đặt trong `OidcIdp.Domain/Models/`
    - _Requirements: 11.2, 12.3, 13.1, 14.5_
  - [x] 24.2 Định nghĩa interfaces: `IUserService`, `IRegistrationService`, `IPasswordResetService`, `IEmailService`
    - Đặt trong `OidcIdp.Domain/Interfaces/`
    - _Requirements: 11.3, 12.4, 13.2, 14.2_

- [x] 25. Triển khai UserService
  - [x] 25.1 Implement `UserService` với EF Core: `GetProfileAsync`, `UpdateProfileAsync`, `GetAllUsersAsync`, `SetUserActiveAsync`, `AssignRoleAsync`, `RemoveRoleAsync`, `AdminResetPasswordAsync`, `HasRoleAsync`
    - _Requirements: 11.2, 11.3, 12.3, 12.4, 14.9_
  - [x] 25.2 Viết unit tests cho `UserService`: lấy profile, cập nhật profile, toggle active, assign/remove role, admin reset password
    - _Requirements: 11.2, 11.3, 12.4_

- [x] 26. Triển khai RegistrationService
  - [x] 26.1 Implement `RegistrationService`: validate username/email unique, hash password BCrypt, tạo user với role `user`, ghi audit log `user_registered`
    - _Requirements: 13.2, 13.3, 13.4_
  - [x] 26.2 Viết unit tests cho `RegistrationService`: đăng ký thành công, username đã tồn tại, email đã tồn tại, password không khớp
    - _Requirements: 13.2, 13.3_

- [x] 27. Triển khai EmailService và PasswordResetService
  - [x] 27.1 Implement `EmailService` dùng `System.Net.Mail.SmtpClient`: đọc config từ `appsettings.json` (host, port, username, password, SSL), gửi email HTML
    - _Requirements: 14.8_
  - [x] 27.2 Implement `PasswordResetService`: `InitiateResetAsync` (tạo token, hash SHA256, lưu DB, gửi email), `ValidateTokenAsync`, `ResetPasswordAsync` (cập nhật password, đánh dấu token used)
    - _Requirements: 14.2, 14.3, 14.5, 14.6, 14.7_
  - [x] 27.3 Viết unit tests cho `PasswordResetService`: tạo token, validate token hợp lệ, validate token hết hạn, reset thành công, token đã dùng
    - _Requirements: 14.2, 14.6, 14.7_

- [x] 28. Đăng ký DI và cấu hình SMTP
  - [x] 28.1 Đăng ký `IUserService`, `IRegistrationService`, `IPasswordResetService`, `IEmailService` vào DI container trong `Program.cs`
    - _Requirements: 11.1, 12.1, 13.1, 14.1_
  - [x] 28.2 Thêm cấu hình SMTP vào `appsettings.json` và `appsettings.Development.json`
    - _Requirements: 14.8_

- [x] 29. Razor Pages — Profile
  - [x] 29.1 Tạo `Pages/Profile.cshtml` + `Profile.cshtml.cs`:
    - Hiển thị thông tin user: avatar, given_name, family_name, email, username, ngày tạo
    - Form cập nhật: given_name, family_name, picture_url
    - Hiển thị session info và roles
    - Nút đăng xuất toàn cục
    - Redirect về `/Login` nếu không có session
    - _Requirements: 11.1, 11.2, 11.3, 11.4, 11.5_
  - [x] 29.2 Cập nhật `Login.cshtml.cs`: sau khi đăng nhập thành công (direct mode) redirect về `/Profile` thay vì `/Account`
    - _Requirements: 11.1_

- [x] 30. Razor Pages — Register
  - [x] 30.1 Tạo `Pages/Register.cshtml` + `Register.cshtml.cs`:
    - Form: username, email, password, confirm_password, given_name, family_name
    - Client-side validation + server-side validation
    - Hiển thị lỗi inline cho từng trường
    - Sau khi thành công: redirect `/Login?registered=true`
    - Link quay về `/Login`
    - _Requirements: 13.1, 13.2, 13.3, 13.4, 13.5_
  - [x] 30.2 Cập nhật `Pages/Login.cshtml`: hiển thị thông báo thành công khi `?registered=true` hoặc `?reset=true`
    - _Requirements: 13.4, 14.6_

- [x] 31. Razor Pages — Forgot Password và Reset Password
  - [x] 31.1 Tạo `Pages/ForgotPassword.cshtml` + `ForgotPassword.cshtml.cs`:
    - Form nhập email
    - Sau khi submit: luôn hiển thị "Kiểm tra email của bạn" (không lộ user tồn tại hay không)
    - Link quay về `/Login`
    - _Requirements: 14.1, 14.2, 14.4_
  - [x] 31.2 Tạo `Pages/ResetPassword.cshtml` + `ResetPassword.cshtml.cs`:
    - GET: validate token → hiển thị form hoặc thông báo lỗi
    - Form: new_password, confirm_password
    - Sau khi thành công: redirect `/Login?reset=true`
    - _Requirements: 14.5, 14.6, 14.7_

- [x] 32. Razor Pages — Admin Users
  - [x] 32.1 Tạo `Pages/Admin/Users.cshtml` + `Users.cshtml.cs`:
    - Yêu cầu role `admin` (redirect 403 nếu không có quyền)
    - Hiển thị danh sách users: avatar, username, email, roles, active status
    - Toggle active/inactive
    - Assign/remove roles
    - Admin reset password (modal form)
    - _Requirements: 12.3, 12.4, 12.7, 14.9_
  - [x] 32.2 Tạo `Pages/Admin/_AdminLayout.cshtml`: layout riêng cho admin với sidebar navigation
    - _Requirements: 12.3_

- [x] 33. Razor Pages — Admin Clients
  - [x] 33.1 Tạo `Pages/Admin/Clients.cshtml` + `Clients.cshtml.cs`:
    - Yêu cầu role `admin`
    - Hiển thị danh sách clients: client_id, name, type, scopes, redirect_uris, active status
    - Toggle active/inactive
    - Edit allowed_scopes (multi-select hoặc tag input)
    - Edit redirect_uris
    - Delete client
    - _Requirements: 12.5, 12.6, 12.7_

- [x] 34. Authorization Middleware cho Admin Pages
  - [x] 34.1 Tạo `RequireRoleFilter` hoặc dùng Razor Pages conventions để bảo vệ `/Admin/*`
    - Redirect về `/Profile` với thông báo lỗi nếu không có quyền
    - _Requirements: 12.7_
  - [x] 34.2 Tạo helper `SessionExtensions` để lấy userId và roles từ session cookie trong Razor Pages
    - _Requirements: 12.3, 12.7_

- [x] 35. Unit Tests — Services Mới
  - [x] 35.1 Viết unit tests cho `UserService` (bổ sung): lấy danh sách users, set active, assign role, remove role, admin reset password, kiểm tra role
    - _Requirements: 12.3, 12.4_
  - [x] 35.2 Viết unit tests cho `RegistrationService` (bổ sung): đăng ký thành công với role mặc định, audit log được ghi
    - _Requirements: 13.4_
  - [x] 35.3 Viết unit tests cho `PasswordResetService` (bổ sung): email không tồn tại vẫn trả về success (security), token one-time use
    - _Requirements: 14.4, 14.6_
  - [x] 35.4 Viết unit tests cho `EmailService`: mock SMTP, kiểm tra email được gửi đúng địa chỉ và nội dung
    - _Requirements: 14.2_

- [x] 36. Integration Tests — Flows Mới
  - [x] 36.1 Viết integration test `RegistrationFlowTests`: đăng ký → login → lấy profile
    - Dùng Testcontainers (PostgreSQL + Redis)
    - _Requirements: 13.1, 13.2, 13.4, 11.1_
  - [x] 36.2 Viết integration test `PasswordResetFlowTests`: forgot password → validate token → reset → login với mật khẩu mới
    - Mock `IEmailService` để capture reset link
    - _Requirements: 14.2, 14.5, 14.6_
  - [x] 36.3 Viết integration test `AdminFlowTests`: login admin → lấy danh sách users → toggle active → assign role
    - _Requirements: 12.3, 12.4_
  - [x] 36.4 Viết integration test `AdminClientsTests`: login admin → lấy danh sách clients → update scopes → toggle active
    - _Requirements: 12.5, 12.6_

- [x] 37. Checkpoint — Chạy toàn bộ tests sau khi thêm features mới
  - Chạy `dotnet test tests/OidcIdp.UnitTests` — đảm bảo tất cả unit tests pass
  - Chạy `dotnet test tests/OidcIdp.IntegrationTests` — đảm bảo integration tests pass (yêu cầu Docker)
  - Kiểm tra build không có lỗi
  - Test thủ công các luồng: register → login → profile, forgot password → reset → login, admin manage users/clients
