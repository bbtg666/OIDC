# Tài Liệu Thiết Kế Kỹ Thuật: OIDC Identity Provider

## Tổng Quan (Overview)

Hệ thống OIDC Identity Provider (IdP) là một Authorization Server tuân thủ chuẩn OpenID Connect Core 1.0 và OAuth 2.0. Hệ thống cung cấp dịch vụ xác thực tập trung cho nhiều ứng dụng client (Relying Parties), hỗ trợ Single Sign-On (SSO), quản lý vòng đời token, và bảo mật theo các RFC tiêu chuẩn.

### Mục Tiêu Thiết Kế

- **Tuân thủ chuẩn**: Triển khai đầy đủ OIDC Core 1.0, OAuth 2.0 (RFC 6749), PKCE (RFC 7636), Token Revocation (RFC 7009), Dynamic Client Registration (RFC 7591), và OIDC Discovery (RFC 8414).
- **Bảo mật theo chiều sâu**: TLS bắt buộc, PKCE, CSRF protection, rate limiting, audit logging.
- **Hiệu năng**: Xác thực token dưới 500ms, hỗ trợ nhiều RP đồng thời.
- **Khả năng mở rộng**: Kiến trúc stateless cho Authorization Server, session/token state lưu trong Redis.

### Tech Stack

| Thành phần | Công nghệ |
|---|---|
| Runtime | .NET 8 (ASP.NET Core) |
| Ngôn ngữ | C# 12 |
| Database chính | PostgreSQL 16 |
| Cache / Session Store | Redis 7 |
| JWT Library | `Microsoft.IdentityModel.Tokens` + `System.IdentityModel.Tokens.Jwt` |
| ORM | Entity Framework Core 8 |
| Property-Based Testing | FsCheck (F# / C# adapter) |
| Unit Testing | xUnit |
| Container | Docker + Docker Compose |

---

## Kiến Trúc (Architecture)

### Sơ Đồ Tổng Thể

```mermaid
graph TB
    subgraph "Relying Parties"
        RP1[Web App]
        RP2[SPA / Mobile]
        RP3[API Client]
    end

    subgraph "OIDC Identity Provider"
        subgraph "API Layer (ASP.NET Core)"
            AUTH[Authorization Endpoint<br/>/oauth2/authorize]
            TOKEN[Token Endpoint<br/>/oauth2/token]
            USERINFO[UserInfo Endpoint<br/>/oauth2/userinfo]
            REVOKE[Revocation Endpoint<br/>/oauth2/revoke]
            DISCOVERY[Discovery Endpoint<br/>/.well-known/openid-configuration]
            JWKS[JWKS Endpoint<br/>/.well-known/jwks.json]
            REG[Client Registration<br/>/oauth2/register]
        end

        subgraph "Domain Services"
            AS[AuthorizationService]
            TS[TokenService]
            SS[SessionService]
            CS[ConsentService]
            CV[CredentialValidator]
            CR[ClientRegistry]
        end

        subgraph "Infrastructure"
            PG[(PostgreSQL<br/>Users, Clients,<br/>Consents, AuditLogs)]
            RD[(Redis<br/>Sessions, AuthCodes,<br/>Token Blacklist)]
            KS[Key Store<br/>RSA Key Pairs]
        end
    end

    RP1 & RP2 & RP3 --> AUTH
    RP1 & RP2 & RP3 --> TOKEN
    RP1 & RP2 & RP3 --> USERINFO
    RP1 & RP2 & RP3 --> REVOKE
    RP1 & RP2 & RP3 --> DISCOVERY
    RP1 & RP2 & RP3 --> JWKS

    AUTH --> AS
    TOKEN --> TS
    USERINFO --> TS
    REVOKE --> TS
    REG --> CR

    AS --> SS
    AS --> CS
    AS --> CV
    TS --> KS

    SS --> RD
    TS --> RD
    AS --> PG
    CR --> PG
    CS --> PG
    CV --> PG
```

### Luồng Authorization Code + PKCE

```mermaid
sequenceDiagram
    participant User as End_User (Browser)
    participant RP as Relying Party
    participant IDP as OIDC IdP

    RP->>User: Redirect đến /oauth2/authorize?<br/>response_type=code&client_id=...&<br/>code_challenge=...&code_challenge_method=S256
    User->>IDP: GET /oauth2/authorize (với params)
    IDP->>IDP: Validate request params, client_id, redirect_uri
    IDP->>User: Hiển thị Login Page
    User->>IDP: POST credentials (username/password)
    IDP->>IDP: CredentialValidator.Validate()
    alt MFA bật
        IDP->>User: Yêu cầu OTP/TOTP
        User->>IDP: Gửi OTP
    end
    IDP->>IDP: Kiểm tra Consent
    alt Cần Consent
        IDP->>User: Hiển thị Consent Screen
        User->>IDP: Đồng ý / Từ chối
    end
    IDP->>IDP: Tạo AuthorizationCode (TTL 10 phút, lưu Redis)
    IDP->>User: Redirect về redirect_uri?code=...&state=...
    User->>RP: Chuyển tiếp code
    RP->>IDP: POST /oauth2/token<br/>(code, code_verifier, client_id, redirect_uri)
    IDP->>IDP: Verify PKCE: SHA256(code_verifier) == code_challenge
    IDP->>IDP: Tạo Access_Token (JWT/RS256), ID_Token, Refresh_Token
    IDP->>RP: { access_token, id_token, refresh_token, expires_in }
    RP->>IDP: GET /oauth2/userinfo (Bearer access_token)
    IDP->>RP: { sub, name, email, ... }
```

### Chiến Lược Lưu Trữ

| Dữ liệu | Nơi lưu | Lý do |
|---|---|---|
| User accounts, credentials | PostgreSQL | Persistent, ACID |
| Client registrations | PostgreSQL | Persistent, cần query phức tạp |
| Consent records | PostgreSQL | Persistent, audit trail |
| Audit logs | PostgreSQL | Persistent, append-only |
| Authorization Codes | Redis (TTL 10 phút) | Ephemeral, cần expire tự động |
| Sessions | Redis (TTL 8 giờ) | Ephemeral, high-read |
| Token blacklist (revoked) | Redis (TTL = token expiry) | Fast lookup, tự expire |
| RSA Key Pairs | File system / Secret Manager | Persistent, ít thay đổi |

---

## Các Thành Phần và Giao Diện (Components and Interfaces)

### 1. AuthorizationService

```csharp
public interface IAuthorizationService
{
    // Validate và khởi tạo authorization request
    Task<AuthorizationRequestResult> ValidateAuthorizationRequestAsync(
        AuthorizationRequest request, CancellationToken ct = default);

    // Tạo authorization code sau khi user xác thực thành công
    Task<string> IssueAuthorizationCodeAsync(
        string userId, AuthorizationRequest request, CancellationToken ct = default);

    // Xử lý token request (exchange code -> tokens)
    Task<TokenResponse> ExchangeCodeForTokensAsync(
        TokenRequest request, CancellationToken ct = default);
}
```

### 2. TokenService

```csharp
public interface ITokenService
{
    // Cấp phát bộ token (access + id + refresh)
    Task<TokenSet> IssueTokenSetAsync(
        TokenIssuanceContext context, CancellationToken ct = default);

    // Xác minh access token (validate signature + claims)
    Task<ClaimsPrincipal> ValidateAccessTokenAsync(
        string accessToken, CancellationToken ct = default);

    // Refresh token rotation
    Task<TokenSet> RefreshTokensAsync(
        string refreshToken, string clientId, CancellationToken ct = default);

    // Thu hồi token
    Task RevokeTokenAsync(
        string token, string tokenTypeHint, string clientId, CancellationToken ct = default);

    // Kiểm tra token có bị thu hồi không
    Task<bool> IsTokenRevokedAsync(string jti, CancellationToken ct = default);
}
```

### 3. SessionService

```csharp
public interface ISessionService
{
    // Tạo phiên mới sau khi xác thực thành công
    Task<Session> CreateSessionAsync(
        string userId, string clientId, IEnumerable<string> scopes,
        CancellationToken ct = default);

    // Lấy phiên hiện tại (SSO check)
    Task<Session?> GetActiveSessionAsync(
        string sessionId, CancellationToken ct = default);

    // Vô hiệu hóa phiên (logout)
    Task InvalidateSessionAsync(string sessionId, CancellationToken ct = default);

    // Global logout: vô hiệu hóa tất cả phiên của user
    Task InvalidateAllUserSessionsAsync(
        string userId, CancellationToken ct = default);
}
```

### 4. ClientRegistry

```csharp
public interface IClientRegistry
{
    // Đăng ký client mới (Dynamic Registration RFC 7591)
    Task<ClientRegistrationResponse> RegisterClientAsync(
        ClientRegistrationRequest request, CancellationToken ct = default);

    // Lấy thông tin client
    Task<OidcClient?> GetClientAsync(
        string clientId, CancellationToken ct = default);

    // Xác minh client credentials
    Task<bool> ValidateClientSecretAsync(
        string clientId, string clientSecret, CancellationToken ct = default);

    // Kiểm tra redirect_uri có hợp lệ không
    bool IsRedirectUriAllowed(OidcClient client, string redirectUri);
}
```

### 5. CredentialValidator

```csharp
public interface ICredentialValidator
{
    // Xác minh username/password
    Task<CredentialValidationResult> ValidateAsync(
        string username, string password, CancellationToken ct = default);

    // Kiểm tra tài khoản có bị khóa không
    Task<LockStatus> GetLockStatusAsync(
        string username, CancellationToken ct = default);

    // Ghi nhận lần đăng nhập thất bại
    Task RecordFailedAttemptAsync(
        string username, CancellationToken ct = default);
}
```

### 6. ConsentService

```csharp
public interface IConsentService
{
    // Kiểm tra user đã đồng ý với client + scopes chưa
    Task<ConsentCheckResult> CheckConsentAsync(
        string userId, string clientId, IEnumerable<string> requestedScopes,
        CancellationToken ct = default);

    // Lưu quyết định đồng ý
    Task SaveConsentAsync(
        string userId, string clientId, IEnumerable<string> grantedScopes,
        CancellationToken ct = default);
}
```

### 7. AuditLogger

```csharp
public interface IAuditLogger
{
    Task LogAsync(AuditEvent auditEvent, CancellationToken ct = default);
}

public record AuditEvent(
    string EventType,       // login_success, login_failure, token_issued, etc.
    string? UserId,
    string? ClientId,
    string? IpAddress,
    string? Details,
    DateTimeOffset Timestamp
);
```

---

## Mô Hình Dữ Liệu (Data Models)

### PostgreSQL Schema

#### Bảng `users`

```sql
CREATE TABLE users (
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    username        VARCHAR(255) UNIQUE NOT NULL,
    email           VARCHAR(255) UNIQUE NOT NULL,
    email_verified  BOOLEAN NOT NULL DEFAULT FALSE,
    password_hash   VARCHAR(255) NOT NULL,  -- BCrypt
    given_name      VARCHAR(255),
    family_name     VARCHAR(255),
    picture_url     TEXT,
    mfa_enabled     BOOLEAN NOT NULL DEFAULT FALSE,
    mfa_secret      VARCHAR(255),           -- TOTP secret (encrypted)
    is_active       BOOLEAN NOT NULL DEFAULT TRUE,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at      TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
```

#### Bảng `clients`

```sql
CREATE TABLE clients (
    id                  UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    client_id           VARCHAR(255) UNIQUE NOT NULL,
    client_secret_hash  VARCHAR(255),       -- NULL cho public clients
    client_name         VARCHAR(255) NOT NULL,
    client_type         VARCHAR(50) NOT NULL CHECK (client_type IN ('confidential', 'public')),
    redirect_uris       TEXT[] NOT NULL,
    allowed_scopes      TEXT[] NOT NULL DEFAULT ARRAY['openid'],
    grant_types         TEXT[] NOT NULL DEFAULT ARRAY['authorization_code'],
    require_consent     BOOLEAN NOT NULL DEFAULT TRUE,  -- FALSE = first-party, TRUE = third-party
    is_active           BOOLEAN NOT NULL DEFAULT TRUE,
    created_at          TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
```

#### Bảng `consents`

```sql
CREATE TABLE consents (
    id          UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id     UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    client_id   VARCHAR(255) NOT NULL,
    scopes      TEXT[] NOT NULL,
    granted_at  TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (user_id, client_id)
);
```

#### Bảng `audit_logs`

```sql
CREATE TABLE audit_logs (
    id          BIGSERIAL PRIMARY KEY,
    event_type  VARCHAR(100) NOT NULL,
    user_id     UUID REFERENCES users(id),
    client_id   VARCHAR(255),
    ip_address  INET,
    details     JSONB,
    created_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX idx_audit_logs_user_id ON audit_logs(user_id);
CREATE INDEX idx_audit_logs_event_type ON audit_logs(event_type);
CREATE INDEX idx_audit_logs_created_at ON audit_logs(created_at);
```

#### Bảng `failed_login_attempts`

```sql
CREATE TABLE failed_login_attempts (
    id          BIGSERIAL PRIMARY KEY,
    username    VARCHAR(255) NOT NULL,
    ip_address  INET,
    attempted_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX idx_failed_attempts_username_time
    ON failed_login_attempts(username, attempted_at);
```

### Redis Key Schema

| Key Pattern | Kiểu | TTL | Nội dung |
|---|---|---|---|
| `authcode:{code}` | Hash | 10 phút | `{userId, clientId, scopes, redirectUri, codeChallenge, codeChallengeMethod, nonce}` |
| `session:{sessionId}` | Hash | 8 giờ | `{userId, clientId, scopes, createdAt, lastActiveAt}` |
| `revoked:{jti}` | String | = token TTL | `"1"` (tombstone) |
| `lockout:{username}` | String | 15 phút | số lần thất bại |
| `ratelimit:{ip}:{window}` | Counter | 1 phút | số request |

### C# Domain Models

```csharp
// Token payload được ký bằng RS256
public record IdTokenClaims(
    string Iss,         // Issuer
    string Sub,         // Subject (user ID)
    string Aud,         // Audience (client_id)
    long Exp,           // Expiration time (Unix)
    long Iat,           // Issued at (Unix)
    string? Nonce,      // Anti-replay
    string? Name,
    string? Email,
    bool? EmailVerified
);

public record TokenSet(
    string AccessToken,
    string IdToken,
    string? RefreshToken,
    int ExpiresIn,
    string TokenType = "Bearer"
);

public record AuthorizationRequest(
    string ResponseType,
    string ClientId,
    string RedirectUri,
    string Scope,
    string? State,
    string? Nonce,
    string? CodeChallenge,
    string? CodeChallengeMethod
);

public record OidcClient(
    string ClientId,
    string ClientName,
    string ClientType,          // "confidential" | "public"
    string[] RedirectUris,
    string[] AllowedScopes,
    string[] GrantTypes,
    bool RequireConsent = true  // false = first-party, true = third-party (default)
);

public record Session(
    string SessionId,
    string UserId,
    string ClientId,
    string[] Scopes,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt
);
```

---

## Thuộc Tính Đúng Đắn (Correctness Properties)

*Một property là đặc tính hoặc hành vi phải đúng trong mọi lần thực thi hợp lệ của hệ thống — về cơ bản là một phát biểu hình thức về những gì hệ thống phải làm. Properties là cầu nối giữa đặc tả dạng ngôn ngữ tự nhiên và các đảm bảo đúng đắn có thể kiểm chứng tự động.*

### Property 1: Tính Duy Nhất của Client ID

*Với bất kỳ* tập hợp N yêu cầu đăng ký client hợp lệ nào (N >= 2), tất cả `client_id` được cấp phát phải là duy nhất — không có hai client nào nhận cùng một `client_id`.

**Validates: Requirements 1.1**

---

### Property 2: Độ Dài Client Secret

*Với bất kỳ* yêu cầu đăng ký client loại `confidential` nào, `client_secret` được cấp phát phải có độ dài tối thiểu 32 ký tự.

**Validates: Requirements 1.2**

---

### Property 3: Whitelist Redirect URI

*Với bất kỳ* client đã đăng ký nào và bất kỳ `redirect_uri` nào không nằm trong danh sách `redirect_uris` đã đăng ký, hàm `IsRedirectUriAllowed` phải trả về `false` và authorization request phải bị từ chối.

**Validates: Requirements 1.3, 9.4**

---

### Property 4: Validation Trường Bắt Buộc Khi Đăng Ký

*Với bất kỳ* yêu cầu đăng ký client nào thiếu ít nhất một trường bắt buộc (`redirect_uris` hoặc `client_name`), hệ thống phải trả về lỗi `invalid_client_metadata`.

**Validates: Requirements 1.4**

---

### Property 5: Lockout Sau Nhiều Lần Đăng Nhập Thất Bại

*Với bất kỳ* username nào và bất kỳ số lần thất bại N >= 5 trong vòng 10 phút, lần thử tiếp theo phải trả về lỗi `account_locked` và tài khoản phải bị khóa trong 15 phút.

**Validates: Requirements 2.2**

---

### Property 6: Session TTL Sau Xác Thực Thành Công

*Với bất kỳ* user nào xác thực thành công, session được tạo ra phải có thời gian tồn tại đúng bằng 8 giờ (ExpiresAt - CreatedAt == 8 giờ).

**Validates: Requirements 2.3**

---

### Property 7: SSO — Phiên Hợp Lệ Cho Phép Truy Cập Không Cần Xác Thực Lại

*Với bất kỳ* session hợp lệ nào (chưa hết hạn, chưa bị thu hồi), `GetActiveSessionAsync` phải trả về session đó (không null) bất kể RP nào đang yêu cầu.

**Validates: Requirements 2.4**

---

### Property 8: MFA Enforcement

*Với bất kỳ* user nào có MFA được bật, sau khi xác thực thành công bằng password, hệ thống phải yêu cầu bước xác thực thứ hai trước khi cấp phát token — không có ngoại lệ.

**Validates: Requirements 2.6**

---

### Property 9: Authorization Code — Bảo Mật One-Time Use và Code Reuse Detection

*Với bất kỳ* authorization code hợp lệ nào:
1. Code phải có TTL <= 10 phút.
2. Sử dụng code lần thứ hai phải trả về lỗi `invalid_grant`.
3. Khi code bị dùng lại, toàn bộ token đã cấp phát từ lần dùng đầu tiên phải bị thu hồi ngay lập tức.

**Validates: Requirements 3.2, 3.4**

---

### Property 10: PKCE Verification

*Với bất kỳ* authorization request nào có `code_challenge` (method S256), token request chỉ thành công khi và chỉ khi `BASE64URL(SHA256(code_verifier)) == code_challenge`. Mọi `code_verifier` không khớp phải trả về lỗi `invalid_grant`.

**Validates: Requirements 3.5, 3.6**

---

### Property 11: Redirect URI Binding

*Với bất kỳ* authorization flow nào, `redirect_uri` trong token request phải khớp chính xác với `redirect_uri` trong authorization request. Bất kỳ sự không khớp nào phải trả về lỗi `invalid_grant`.

**Validates: Requirements 3.7**

---

### Property 12: ID Token Format và Required Claims

*Với bất kỳ* ID_Token nào được cấp phát, token phải:
1. Có `alg=RS256` trong JWT header.
2. Chứa đầy đủ 5 claim bắt buộc: `iss`, `sub`, `aud`, `exp`, `iat` — tất cả phải có giá trị không null và hợp lệ.
3. Có `exp - iat` phản ánh đúng thời gian sống được cấu hình.

**Validates: Requirements 4.1, 4.2**

---

### Property 13: Access Token TTL

*Với bất kỳ* access token nào được cấp phát theo cấu hình mặc định, `exp - iat` phải bằng đúng 3600 giây.

**Validates: Requirements 4.3**

---

### Property 14: Token Round-Trip — JWKS Verification

*Với bất kỳ* ID_Token nào được cấp phát bởi hệ thống, việc:
1. Lấy JWKS từ `/.well-known/jwks.json`
2. Xác minh chữ ký JWT bằng public key trong JWKS
3. Giải mã payload

phải thành công và trả về payload hợp lệ với đầy đủ claims bắt buộc. Đây là round-trip property cốt lõi của hệ thống.

**Validates: Requirements 4.7, 4.1, 4.2**

---

### Property 15: Refresh Token Rotation

*Với bất kỳ* refresh token hợp lệ nào, sau khi gọi refresh:
1. Access token mới phải khác access token cũ.
2. Refresh token mới phải khác refresh token cũ.
3. Refresh token cũ phải bị thu hồi (sử dụng lại phải trả về `invalid_grant`).

**Validates: Requirements 4.4**

---

### Property 16: Scope-Claim Mapping tại UserInfo Endpoint

*Với bất kỳ* access token hợp lệ nào với tập scopes S, UserInfo Endpoint phải:
1. Trả về đúng và đủ các claims tương ứng với S (không thiếu, không thừa).
2. Nếu S chứa `profile`: trả về `name`, `given_name`, `family_name`, `picture`, `updated_at`.
3. Nếu S chứa `email`: trả về `email`, `email_verified`.
4. Claim `sub` phải khớp với `sub` trong ID_Token tương ứng.

**Validates: Requirements 5.1, 5.3, 5.4, 5.5**

---

### Property 17: Từ Chối Token Không Hợp Lệ tại UserInfo

*Với bất kỳ* token nào thuộc một trong các trạng thái: hết hạn, bị thu hồi, hoặc không hợp lệ (malformed), UserInfo Endpoint phải trả về HTTP 401 với header `WWW-Authenticate: Bearer error="invalid_token"`.

**Validates: Requirements 5.2, 6.3**

---

### Property 18: Token Revocation Cascade

*Với bất kỳ* refresh token nào bị thu hồi, tất cả access tokens được cấp phát từ refresh token đó phải bị đánh dấu là đã thu hồi — `IsTokenRevokedAsync` phải trả về `true` cho tất cả chúng.

**Validates: Requirements 6.1, 6.2**

---

### Property 19: Global Logout Vô Hiệu Hóa Tất Cả Sessions

*Với bất kỳ* user nào có N sessions đang hoạt động (N >= 1), sau khi thực hiện global logout, `GetActiveSessionAsync` phải trả về `null` cho tất cả N session IDs đó.

**Validates: Requirements 6.4**

---

### Property 20: Discovery Endpoint Consistency

*Với bất kỳ* endpoint URL nào được liệt kê trong discovery document (`/.well-known/openid-configuration`), endpoint đó phải thực sự tồn tại và không trả về HTTP 404 hoặc 5xx khi được gọi với request hợp lệ.

**Validates: Requirements 7.4**

---

### Property 21: Consent Enforcement

*Với bất kỳ* cặp (user, client) nào chưa có consent record, và bất kỳ scope nào vượt quá `openid`, `CheckConsentAsync` phải trả về `RequiresConsent=true`.

**Validates: Requirements 8.1**

---

### Property 22: Consent Persistence (Idempotence)

*Với bất kỳ* cặp (user, client, scopes) nào đã được lưu consent, `CheckConsentAsync` phải trả về `RequiresConsent=false` cho cùng tập scopes đó — không hiển thị lại consent screen.

**Validates: Requirements 8.3**

---

### Property 23: Incremental Consent

*Với bất kỳ* user nào đã đồng ý với tập scopes A, khi RP yêu cầu tập scopes B (B ⊃ A), `CheckConsentAsync` chỉ trả về các scopes trong (B \ A) là cần consent — không yêu cầu lại consent cho scopes đã đồng ý.

**Validates: Requirements 8.4**

---

### Property 24: Audit Log Completeness

*Với bất kỳ* sự kiện nào thuộc danh sách: đăng nhập thành công, đăng nhập thất bại, cấp phát token, thu hồi token, đăng xuất — sau khi sự kiện xảy ra, phải có ít nhất một audit log entry với `event_type` tương ứng được ghi vào database.

**Validates: Requirements 9.1**

---

### Property 25: State Parameter Round-Trip (CSRF Protection)

*Với bất kỳ* chuỗi `state` nào (bao gồm ký tự đặc biệt, unicode, chuỗi dài) được gửi trong authorization request, giá trị `state` trong authorization response phải bằng chính xác giá trị `state` đã gửi — không bị thay đổi, encode lại, hay cắt bớt.

**Validates: Requirements 9.3**

---

### Property 26: Rate Limiting Enforcement

*Với bất kỳ* IP address nào gửi N request vượt quá ngưỡng rate limit trong cửa sổ thời gian quy định, request thứ N+1 phải nhận HTTP 429.

**Validates: Requirements 9.5**

---

## Xử Lý Lỗi (Error Handling)

### Chuẩn Hóa Lỗi OAuth 2.0 / OIDC

Tất cả lỗi phải tuân theo định dạng RFC 6749 Section 5.2:

```json
{
  "error": "invalid_grant",
  "error_description": "Authorization code has already been used"
}
```

### Bảng Mã Lỗi

| Tình huống | HTTP Status | Error Code | Mô tả |
|---|---|---|---|
| Authorization code đã dùng | 400 | `invalid_grant` | Code đã được sử dụng, token liên quan bị thu hồi |
| PKCE code_verifier sai | 400 | `invalid_grant` | code_verifier không khớp code_challenge |
| Redirect URI không khớp | 400 | `invalid_grant` | redirect_uri không khớp authorization request |
| Refresh token hết hạn/thu hồi | 400 | `invalid_grant` | Refresh token không hợp lệ |
| Client không tồn tại | 401 | `invalid_client` | client_id không tìm thấy |
| Client secret sai | 401 | `invalid_client` | Xác thực client thất bại |
| Thiếu trường bắt buộc khi đăng ký | 400 | `invalid_client_metadata` | Kèm tên trường bị thiếu |
| Access token không hợp lệ | 401 | `invalid_token` | Trả về qua WWW-Authenticate header |
| Scope không được phép | 400 | `invalid_scope` | Scope không nằm trong allowed_scopes |
| User từ chối consent | 302 | `access_denied` | Redirect về redirect_uri với error param |
| Tài khoản bị khóa | 401 | `account_locked` | Kèm thời gian unlock |
| Rate limit vượt ngưỡng | 429 | - | Kèm Retry-After header |
| Lỗi server nội bộ | 500 | `server_error` | Không lộ chi tiết nội bộ |

### Chiến Lược Xử Lý Lỗi

1. **Không lộ thông tin nhạy cảm**: Lỗi 5xx không được chứa stack trace hay thông tin nội bộ.
2. **Audit log mọi lỗi bảo mật**: Đăng nhập thất bại, token không hợp lệ, PKCE failure đều phải được ghi log.
3. **Fail-safe**: Khi có lỗi không xác định trong luồng authorization, từ chối request và redirect về `redirect_uri` với `error=server_error`.
4. **Idempotent revocation**: Gọi revoke trên token đã bị thu hồi phải trả về HTTP 200 (không phải lỗi) theo RFC 7009.

### ASP.NET Core Error Middleware

```csharp
// Global exception handler - không lộ chi tiết nội bộ
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        context.Response.StatusCode = 500;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            error = "server_error",
            error_description = "An unexpected error occurred"
        });
    });
});
```

---

## Chiến Lược Kiểm Thử (Testing Strategy)

### Tổng Quan

Hệ thống sử dụng chiến lược kiểm thử kép:
- **Unit tests (xUnit)**: Kiểm tra các ví dụ cụ thể, edge cases, và error conditions.
- **Property-based tests (FsCheck)**: Kiểm tra các universal properties trên hàng trăm input ngẫu nhiên.

Cả hai loại bổ sung cho nhau: unit tests bắt các bug cụ thể, property tests xác minh tính đúng đắn tổng quát.

### Thư Viện Kiểm Thử

```xml
<!-- .csproj -->
<PackageReference Include="xunit" Version="2.9.*" />
<PackageReference Include="xunit.runner.visualstudio" Version="2.8.*" />
<PackageReference Include="FsCheck" Version="3.*" />
<PackageReference Include="FsCheck.Xunit" Version="3.*" />
<PackageReference Include="Moq" Version="4.20.*" />
<PackageReference Include="Microsoft.AspNetCore.Mvc.Testing" Version="8.*" />
<PackageReference Include="Testcontainers.PostgreSql" Version="3.*" />
<PackageReference Include="Testcontainers.Redis" Version="3.*" />
```

### Cấu Trúc Test

```
tests/
├── OidcIdp.UnitTests/
│   ├── TokenServiceTests.cs
│   ├── AuthorizationServiceTests.cs
│   ├── ClientRegistryTests.cs
│   ├── ConsentServiceTests.cs
│   ├── CredentialValidatorTests.cs
│   └── Properties/
│       ├── TokenPropertyTests.cs       # Properties 12-15
│       ├── AuthCodePropertyTests.cs    # Properties 9-11
│       ├── ClientPropertyTests.cs      # Properties 1-4
│       ├── SessionPropertyTests.cs     # Properties 5-8
│       ├── UserInfoPropertyTests.cs    # Properties 16-17
│       ├── RevocationPropertyTests.cs  # Properties 18-19
│       ├── ConsentPropertyTests.cs     # Properties 21-23
│       └── SecurityPropertyTests.cs   # Properties 24-26
└── OidcIdp.IntegrationTests/
    ├── DiscoveryEndpointTests.cs       # Property 20, Requirements 7.1-7.3
    ├── JwksEndpointTests.cs            # Requirements 4.6
    ├── ClientRegistrationApiTests.cs   # Requirements 1.6
    └── FullFlowTests.cs                # End-to-end authorization code flow
```

### Cấu Hình Property-Based Tests

Mỗi property test phải chạy tối thiểu **100 iterations**. Tag format: `Feature: oidc-identity-provider, Property {N}: {property_text}`

```csharp
// Ví dụ cấu hình FsCheck với 100 iterations
[Property(MaxTest = 100, Arbitrary = new[] { typeof(OidcArbitraries) })]
// Feature: oidc-identity-provider, Property 14: Token Round-Trip JWKS Verification
public Property IdToken_RoundTrip_JwksVerification(TokenIssuanceContext context)
{
    var tokenSet = _tokenService.IssueTokenSetAsync(context).GetAwaiter().GetResult();
    var jwks = _jwksProvider.GetJwks();
    var principal = _tokenService.ValidateAccessTokenAsync(tokenSet.IdToken).GetAwaiter().GetResult();

    return (principal != null
        && principal.FindFirst("sub") != null
        && principal.FindFirst("iss") != null
        && principal.FindFirst("aud") != null).ToProperty();
}
```

### Generators (FsCheck Arbitraries)

```csharp
public static class OidcArbitraries
{
    // Sinh ngẫu nhiên TokenIssuanceContext hợp lệ
    public static Arbitrary<TokenIssuanceContext> TokenIssuanceContext() =>
        Arb.From(
            from userId in Arb.Generate<Guid>().Select(g => g.ToString())
            from clientId in Gen.Elements("client-a", "client-b", "client-c")
            from scopes in Gen.SubListOf(new[] { "openid", "profile", "email", "offline_access" })
                              .Where(s => s.Contains("openid"))
            select new TokenIssuanceContext(userId, clientId, scopes.ToArray())
        );

    // Sinh ngẫu nhiên PKCE pair (code_verifier, code_challenge)
    public static Arbitrary<PkcePair> PkcePair() =>
        Arb.From(
            from verifier in Gen.ArrayOf(Gen.Choose(65, 122).Select(c => (char)c))
                                .Select(chars => new string(chars))
                                .Where(s => s.Length >= 43 && s.Length <= 128)
            let challenge = Convert.ToBase64String(
                SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_')
            select new PkcePair(verifier, challenge)
        );

    // Sinh ngẫu nhiên state strings (bao gồm edge cases)
    public static Arbitrary<string> StateString() =>
        Arb.Default.NonEmptyString().Generator
            .Select(s => s.Get)
            .ToArbitrary();
}
```

### Unit Tests — Ví Dụ Cụ Thể

```csharp
// Kiểm tra consent screen hiển thị khi chưa có consent
[Fact]
public async Task ConsentScreen_ShownWhenNoExistingConsent()
{
    var result = await _consentService.CheckConsentAsync(
        userId: "user-1",
        clientId: "client-1",
        requestedScopes: new[] { "openid", "profile" });

    Assert.True(result.RequiresConsent);
}

// Kiểm tra user từ chối consent → access_denied
[Fact]
public async Task ConsentDenied_ReturnsAccessDeniedError()
{
    var result = await _authService.HandleConsentDeniedAsync("user-1", "client-1");
    Assert.Equal("access_denied", result.Error);
}

// Kiểm tra discovery document có đủ required fields
[Fact]
public async Task DiscoveryDocument_ContainsAllRequiredFields()
{
    var doc = await _client.GetFromJsonAsync<DiscoveryDocument>(
        "/.well-known/openid-configuration");

    Assert.NotNull(doc.Issuer);
    Assert.NotNull(doc.AuthorizationEndpoint);
    Assert.NotNull(doc.TokenEndpoint);
    Assert.NotNull(doc.JwksUri);
    Assert.NotEmpty(doc.ResponseTypesSupported);
    Assert.NotEmpty(doc.SubjectTypesSupported);
    Assert.NotEmpty(doc.IdTokenSigningAlgValuesSupported);
}
```

### Integration Tests

Integration tests sử dụng **Testcontainers** để spin up PostgreSQL và Redis thực sự:

```csharp
public class FullFlowIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder().Build();
    private readonly RedisContainer _redis = new RedisBuilder().Build();

    // Test end-to-end authorization code + PKCE flow
    [Fact]
    public async Task AuthorizationCodeFlow_WithPkce_ReturnsValidTokens()
    {
        // 1. Register client
        // 2. Start authorization request with code_challenge
        // 3. Authenticate user
        // 4. Exchange code for tokens with code_verifier
        // 5. Verify ID_Token signature with JWKS
        // 6. Call UserInfo endpoint
        // 7. Assert all responses are valid
    }
}
```

### Phân Bổ Test theo Requirements

| Requirement | Property Tests | Unit Tests | Integration Tests |
|---|---|---|---|
| 1. Client Registration | P1, P2, P3, P4 | 1.5 (example) | 1.6 (RFC 7591 API) |
| 2. Authentication + SSO + MFA | P5, P6, P7, P8 | 2.1 (timing), 2.5 | - |
| 3. Auth Code + PKCE | P9, P10, P11 | 3.1 (redirect) | Full flow |
| 4. Token Issuance | P12, P13, P14, P15 | - | 4.6 (JWKS endpoint) |
| 5. UserInfo | P16, P17 | - | - |
| 6. Revocation | P17, P18, P19 | - | - |
| 7. Discovery | P20 | 7.2 (required fields) | 7.1, 7.3 (smoke) |
| 8. Consent | P21, P22, P23 | 8.2 (access_denied) | - |
| 9. Security & Audit | P24, P25, P26 | - | 9.2 (TLS smoke) |


---

## UI Layer (Razor Pages)

### Tổng Quan

Ngoài JSON API, hệ thống cung cấp UI layer dựa trên ASP.NET Core Razor Pages với Tailwind CSS (CDN). UI hỗ trợ hai luồng đăng nhập:

```
Luồng 1 — Direct Login (Pre-authentication):
  User → GET /Login → POST /Login → GET /Account

Luồng 2 — OIDC Flow (App-initiated):
  App → GET /oauth2/authorize → GET /Login?client_id=...&redirect_uri=...
      → POST /Login → Redirect → App callback URL
```

### Pages

#### `/Login` (Login.cshtml + Login.cshtml.cs)

**GET /Login**:
- Nếu có SSO session cookie hợp lệ:
  - Có OIDC params → issue auth code → redirect về app
  - Không có OIDC params → redirect về `/Account`
- Nếu không có session → hiển thị form đăng nhập
- Nếu có `client_id` → load tên client từ `IClientRegistry` để hiển thị

**POST /Login**:
- Validate credentials qua `ICredentialValidator`
- Tạo SSO session qua `ISessionService` (TTL 8 giờ)
- Set session cookie (HttpOnly, SameSite=Lax)
- Nếu có OIDC params → issue auth code → redirect về app
- Nếu không có OIDC params → redirect về `/Account`

**Phát hiện mode**:
```csharp
public bool IsOidcFlow => !string.IsNullOrEmpty(ClientId) && !string.IsNullOrEmpty(RedirectUri);
```

#### `/Account` (Account.cshtml + Account.cshtml.cs)

**GET /Account**:
- Yêu cầu SSO session hợp lệ (redirect về `/Login` nếu không có)
- Hiển thị: User ID, Session ID, thời gian hết hạn, scopes

**POST /Account?handler=Logout**:
- Gọi `ISessionService.InvalidateAllUserSessionsAsync`
- Ghi audit log `logout`
- Xóa session cookie
- Redirect về `/Login`

### Layout

`Pages/Shared/_Layout.cshtml`:
- Tailwind CSS via CDN (`https://cdn.tailwindcss.com`)
- Dark gradient background: `from-slate-900 via-blue-950 to-slate-900`
- Centered card layout

### Dev Endpoint

`GET /dev/seed` (Development only):
- Gọi `DatabaseSeeder.SeedAsync` để seed test data
- Trả về `{"message": "Seed data applied successfully."}`

### Cấu Trúc Files

```
src/OidcIdp.Api/
├── Pages/
│   ├── _ViewStart.cshtml
│   ├── _ViewImports.cshtml
│   ├── Login.cshtml
│   ├── Login.cshtml.cs
│   ├── Account.cshtml
│   ├── Account.cshtml.cs
│   └── Shared/
│       └── _Layout.cshtml
```


---

## UI Layer v2 — Profile, Admin, Register, Password Reset

### Tổng Quan Các Trang Mới

```
/Login           → Đăng nhập (đã có, giữ nguyên logic 2 mode)
/Profile         → Thông tin cá nhân + cập nhật (thay /Account)
/Register        → Đăng ký tài khoản mới
/ForgotPassword  → Nhập email nhận link reset
/ResetPassword   → Đặt mật khẩu mới từ link email
/Admin/Users     → Quản lý tất cả users (chỉ admin)
/Admin/Clients   → Quản lý clients và scopes (chỉ admin)
```

### Database Schema Bổ Sung

#### Bảng `roles`
```sql
CREATE TABLE roles (
    id          UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    name        VARCHAR(50) UNIQUE NOT NULL,  -- 'admin', 'user', ...
    description VARCHAR(255),
    created_at  TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
```

#### Bảng `user_roles`
```sql
CREATE TABLE user_roles (
    user_id    UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    role_id    UUID NOT NULL REFERENCES roles(id) ON DELETE CASCADE,
    granted_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    PRIMARY KEY (user_id, role_id)
);
```

#### Bảng `password_resets`
```sql
CREATE TABLE password_resets (
    id         UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id    UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    token_hash VARCHAR(255) NOT NULL,  -- SHA256 hash của token
    expires_at TIMESTAMPTZ NOT NULL,
    used_at    TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX idx_password_resets_token_hash ON password_resets(token_hash);
```

### C# Entity Classes Mới

```csharp
// RoleEntity.cs
[Table("roles")]
public class RoleEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<UserRoleEntity> UserRoles { get; set; } = new List<UserRoleEntity>();
}

// UserRoleEntity.cs
[Table("user_roles")]
public class UserRoleEntity
{
    public Guid UserId { get; set; }
    public Guid RoleId { get; set; }
    public DateTimeOffset GrantedAt { get; set; }
    public UserEntity? User { get; set; }
    public RoleEntity? Role { get; set; }
}

// PasswordResetEntity.cs
[Table("password_resets")]
public class PasswordResetEntity
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public UserEntity? User { get; set; }
}
```

### Interfaces Mới

```csharp
// IUserService.cs — quản lý user profile và admin operations
public interface IUserService
{
    Task<UserProfileResult> GetProfileAsync(string userId, CancellationToken ct = default);
    Task UpdateProfileAsync(string userId, UpdateProfileRequest request, CancellationToken ct = default);
    Task<IEnumerable<UserListItem>> GetAllUsersAsync(CancellationToken ct = default);
    Task SetUserActiveAsync(string userId, bool isActive, CancellationToken ct = default);
    Task AssignRoleAsync(string userId, string roleName, CancellationToken ct = default);
    Task RemoveRoleAsync(string userId, string roleName, CancellationToken ct = default);
    Task AdminResetPasswordAsync(string userId, string newPassword, CancellationToken ct = default);
    Task<bool> HasRoleAsync(string userId, string roleName, CancellationToken ct = default);
}

// IRegistrationService.cs — đăng ký tài khoản mới
public interface IRegistrationService
{
    Task<RegistrationResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
}

// IPasswordResetService.cs — quên mật khẩu
public interface IPasswordResetService
{
    Task InitiateResetAsync(string email, CancellationToken ct = default);
    Task<bool> ValidateTokenAsync(string token, CancellationToken ct = default);
    Task<ResetPasswordResult> ResetPasswordAsync(string token, string newPassword, CancellationToken ct = default);
}

// IEmailService.cs — gửi email
public interface IEmailService
{
    Task SendPasswordResetEmailAsync(string toEmail, string resetLink, CancellationToken ct = default);
}
```

### Razor Pages Mới

#### `/Profile` (thay `/Account`)
- **GET**: Load user info từ DB, hiển thị form cập nhật + session info
- **POST handler=UpdateProfile**: Validate + lưu `given_name`, `family_name`, `picture_url`
- **POST handler=Logout**: Invalidate all sessions + xóa cookie

#### `/Register`
- **GET**: Hiển thị form đăng ký
- **POST**: Validate → tạo user với role `user` → redirect `/Login?registered=true`

#### `/ForgotPassword`
- **GET**: Hiển thị form nhập email
- **POST**: Tạo reset token → gửi email → hiển thị "Kiểm tra email của bạn"

#### `/ResetPassword`
- **GET**: Validate token → hiển thị form đặt mật khẩu mới (hoặc lỗi nếu token hết hạn)
- **POST**: Validate → cập nhật password → xóa token → redirect `/Login?reset=true`

#### `/Admin/Users`
- **GET**: Yêu cầu role `admin` → hiển thị danh sách users với pagination
- **POST handler=ToggleActive**: Bật/tắt `is_active`
- **POST handler=AssignRole**: Gán role
- **POST handler=RemoveRole**: Xóa role
- **POST handler=ResetPassword**: Admin reset password trực tiếp

#### `/Admin/Clients`
- **GET**: Yêu cầu role `admin` → hiển thị danh sách clients
- **POST handler=ToggleActive**: Bật/tắt client
- **POST handler=UpdateScopes**: Cập nhật `allowed_scopes`
- **POST handler=UpdateRedirectUris**: Cập nhật `redirect_uris`
- **POST handler=Delete**: Xóa client

### SMTP Configuration

```json
// appsettings.json
{
  "Email": {
    "SmtpHost": "smtp.gmail.com",
    "SmtpPort": 587,
    "SmtpUsername": "your-email@gmail.com",
    "SmtpPassword": "your-app-password",
    "FromAddress": "noreply@your-domain.com",
    "FromName": "Identity Provider",
    "EnableSsl": true
  }
}
```

### Authorization Middleware

```csharp
// Razor Pages convention — yêu cầu admin role
builder.Services.AddRazorPages(options =>
{
    options.Conventions.AddFolderApplicationModelConvention("/Admin",
        model => model.Filters.Add(new RequireRoleFilter("admin")));
});
```

### Luồng Đầy Đủ

```
Direct login (không có OIDC params):
  GET /Login → POST /Login → GET /Profile

OIDC flow (từ app ngoài):
  GET /oauth2/authorize → GET /Login?client_id=...
  → POST /Login → Redirect → App callback URL (KHÔNG qua /Profile)

Đăng ký:
  GET /Register → POST /Register → GET /Login?registered=true

Quên mật khẩu:
  GET /ForgotPassword → POST /ForgotPassword → Email sent
  → User click link → GET /ResetPassword?token=...
  → POST /ResetPassword → GET /Login?reset=true

Admin quản lý:
  GET /Admin/Users → POST /Admin/Users?handler=ToggleActive
  GET /Admin/Clients → POST /Admin/Clients?handler=UpdateScopes
```
