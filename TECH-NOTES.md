# Tech Notes — OIDC Identity Provider

Tài liệu này giải thích vai trò của các công nghệ quan trọng trong project.

---

## Redis — Vai Trò và Nhiệm Vụ

Redis là **in-memory data store** được dùng cho tất cả dữ liệu **ephemeral** (tạm thời, tự expire) trong hệ thống. Lý do chọn Redis thay vì PostgreSQL cho các dữ liệu này: **tốc độ đọc/ghi cực nhanh** (microseconds) và **TTL tự động** (key tự xóa sau khi hết hạn).

### Redis lưu trữ gì?

| Key Pattern | Kiểu | TTL | Nội dung | Mục đích |
|---|---|---|---|---|
| `session:{sessionId}` | String (JSON) | 8 giờ | `{userId, clientId, scopes, createdAt, expiresAt}` | SSO session — cho phép user đăng nhập 1 lần dùng nhiều app |
| `user_sessions:{userId}` | Set | 8 giờ | Danh sách sessionId của user | Để global logout — xóa tất cả sessions của 1 user |
| `authcode:{code}` | String (JSON) | 10 phút | `{userId, clientId, scopes, redirectUri, codeChallenge, nonce}` | Authorization Code tạm thời trong OIDC flow |
| `authcode_used:{code}` | String | 15 phút | `"1"` (tombstone) | Phát hiện code reuse — nếu code đã dùng, cascade revoke tokens |
| `refresh:{token}` | String (JSON) | 30 ngày | `{userId, clientId, scopes, accessTokenJti}` | Refresh Token — dùng để lấy Access Token mới |
| `revoked:{jti}` | String | = token TTL còn lại | `"1"` (tombstone) | Blacklist token đã bị revoke — kiểm tra khi validate token |
| `lockout:{username}` | String | 15 phút | Số lần đăng nhập sai | Account lockout — khóa tài khoản sau 5 lần sai |

### Tại sao không dùng PostgreSQL cho những thứ này?

- **Sessions**: Cần đọc mỗi request (mỗi page load) → PostgreSQL quá chậm
- **Authorization Codes**: Chỉ sống 10 phút, cần expire tự động → Redis TTL hoàn hảo
- **Token Blacklist**: Cần lookup cực nhanh khi validate token → Redis O(1)
- **Lockout**: Cần expire tự động sau 15 phút → Redis TTL

### Flow ví dụ — Login với SSO

```
1. User login → SessionService.CreateSessionAsync()
   → Redis: SET session:{uuid} {json} EX 28800 (8 giờ)
   → Redis: SADD user_sessions:{userId} {sessionId}

2. User mở App B → GET /oauth2/authorize
   → AuthorizationController đọc cookie oidc_session
   → Redis: GET session:{sessionId} → còn hợp lệ
   → Issue authorization code ngay, không hỏi login lại (SSO!)

3. User logout → SessionService.InvalidateAllUserSessionsAsync()
   → Redis: SMEMBERS user_sessions:{userId} → lấy tất cả sessionId
   → Redis: DEL session:{id1} session:{id2} ... (xóa tất cả)
   → Redis: DEL user_sessions:{userId}
```

---

## PostgreSQL — Vai Trò và Nhiệm Vụ

PostgreSQL lưu tất cả dữ liệu **persistent** (cần tồn tại lâu dài, cần query phức tạp).

---

### Bảng `users`

**Lưu gì**: Tài khoản người dùng cuối (End Users).

| Cột | Kiểu | Ý nghĩa |
|---|---|---|
| `id` | UUID PK | Định danh duy nhất của user — dùng làm `sub` claim trong JWT |
| `username` | VARCHAR UNIQUE | Tên đăng nhập |
| `email` | VARCHAR UNIQUE | Email — dùng để gửi reset password |
| `email_verified` | BOOL | Email đã xác minh chưa — trả về trong UserInfo endpoint |
| `password_hash` | VARCHAR | BCrypt hash của password — KHÔNG lưu plain text |
| `given_name` | VARCHAR | Tên (first name) — trả về khi scope `profile` |
| `family_name` | VARCHAR | Họ (last name) — trả về khi scope `profile` |
| `picture_url` | TEXT | URL ảnh đại diện — trả về khi scope `profile` |
| `mfa_enabled` | BOOL | Có bật 2FA không — nếu true, login cần bước thứ 2 |
| `mfa_secret` | VARCHAR | TOTP secret (encrypted) — dùng để verify OTP |
| `is_active` | BOOL | Tài khoản có bị vô hiệu hóa không — admin có thể toggle |
| `created_at` | TIMESTAMPTZ | Ngày tạo tài khoản |
| `updated_at` | TIMESTAMPTZ | Lần cập nhật profile gần nhất |

**Dùng ở đâu**: `CredentialValidator` (login), `UserService` (profile), `RegistrationService` (đăng ký), `PasswordResetService` (reset password), `UserInfo endpoint`.

---

### Bảng `clients`

**Lưu gì**: Các ứng dụng (Relying Parties) đã đăng ký với IdP.

| Cột | Kiểu | Ý nghĩa |
|---|---|---|
| `id` | UUID PK | Internal ID |
| `client_id` | VARCHAR UNIQUE | ID công khai của app — gửi trong mọi OIDC request |
| `client_secret_hash` | VARCHAR NULL | BCrypt hash của secret — NULL nếu là public client |
| `client_name` | VARCHAR | Tên hiển thị trên trang login ("App X đang yêu cầu...") |
| `client_type` | VARCHAR | `confidential` (server-side) hoặc `public` (SPA/mobile) |
| `redirect_uris` | TEXT[] | Whitelist các URL được phép redirect về sau login |
| `allowed_scopes` | TEXT[] | Scopes tối đa client được phép yêu cầu |
| `grant_types` | TEXT[] | Loại grant được phép (`authorization_code`, `refresh_token`) |
| `is_active` | BOOL | Client có bị vô hiệu hóa không — admin có thể toggle |
| `created_at` | TIMESTAMPTZ | Ngày đăng ký |

**Dùng ở đâu**: `ClientRegistry` (validate client_id, redirect_uri), `AuthorizationService` (validate request), `Admin/Clients page` (quản lý).

---

### Bảng `consents`

**Lưu gì**: Quyết định đồng ý của user — user X đã cho phép app Y truy cập scopes nào.

| Cột | Kiểu | Ý nghĩa |
|---|---|---|
| `id` | UUID PK | Internal ID |
| `user_id` | UUID FK → users | User đã đồng ý |
| `client_id` | VARCHAR | App được đồng ý (không FK vì client có thể bị xóa) |
| `scopes` | TEXT[] | Danh sách scopes đã được đồng ý (`["profile", "email"]`) |
| `granted_at` | TIMESTAMPTZ | Thời điểm đồng ý gần nhất |

**Unique constraint**: `(user_id, client_id)` — mỗi cặp user+client chỉ có 1 record, update khi có scope mới.

**Dùng ở đâu**: `ConsentService.CheckConsentAsync()` — kiểm tra trước khi issue authorization code. Nếu user chưa đồng ý scope mới → hiển thị consent screen.

**Logic incremental consent**: Nếu user đã đồng ý `["profile"]` trước đó, lần này app yêu cầu thêm `email` → chỉ hỏi consent cho `email`, không hỏi lại `profile`.

---

### Bảng `audit_logs`

**Lưu gì**: Log tất cả sự kiện bảo mật quan trọng — append-only, không bao giờ xóa.

| Cột | Kiểu | Ý nghĩa |
|---|---|---|
| `id` | BIGSERIAL PK | Auto-increment ID |
| `event_type` | VARCHAR | Loại sự kiện (xem bảng bên dưới) |
| `user_id` | UUID NULL | User liên quan (null nếu chưa biết user) |
| `client_id` | VARCHAR NULL | App liên quan |
| `ip_address` | VARCHAR NULL | IP của request |
| `details` | JSONB NULL | Chi tiết bổ sung dạng JSON |
| `created_at` | TIMESTAMPTZ | Thời điểm xảy ra |

**Các `event_type` hiện có**:

| event_type | Khi nào |
|---|---|
| `login_success` | Đăng nhập thành công |
| `login_failure` | Đăng nhập sai password hoặc bị khóa |
| `logout` | Đăng xuất (global logout) |
| `token_issued` | Cấp phát token |
| `token_revoked` | Thu hồi token |
| `user_registered` | Đăng ký tài khoản mới |

**Dùng ở đâu**: `AuditLogger` service — được inject vào `LoginController`, `Login.cshtml.cs`, `Profile.cshtml.cs`, `LogoutController`, `RegistrationService`.

---

### Bảng `failed_login_attempts`

**Lưu gì**: Mỗi lần đăng nhập sai — dùng để đếm và kích hoạt account lockout.

| Cột | Kiểu | Ý nghĩa |
|---|---|---|
| `id` | BIGSERIAL PK | Auto-increment ID |
| `username` | VARCHAR | Username đã thử đăng nhập sai |
| `ip_address` | VARCHAR NULL | IP của request |
| `attempted_at` | TIMESTAMPTZ | Thời điểm thử |

**Index**: `(username, attempted_at)` — để query nhanh "username X đã sai bao nhiêu lần trong 10 phút qua".

**Dùng ở đâu**: `CredentialValidator.RecordFailedAttemptAsync()` — ghi mỗi lần sai. `GetLockStatusAsync()` — đếm số lần sai trong 10 phút. Kết hợp với Redis `lockout:{username}` để quyết định có khóa không.

**Lưu ý**: Bảng này sẽ tích lũy nhiều records theo thời gian — nên có job cleanup định kỳ xóa records cũ (> 1 giờ).

---

### Bảng `roles`

**Lưu gì**: Danh sách các roles trong hệ thống.

| Cột | Kiểu | Ý nghĩa |
|---|---|---|
| `id` | UUID PK | Internal ID |
| `name` | VARCHAR UNIQUE | Tên role (`admin`, `user`) |
| `created_at` | TIMESTAMPTZ | Ngày tạo |

**Roles mặc định** (seeded):
- `admin` — có thể truy cập `/Admin/*`, quản lý users và clients
- `user` — role mặc định khi đăng ký

**Dùng ở đâu**: `UserService.AssignRoleAsync()`, `UserService.HasRoleAsync()`, `Admin/Users page`.

---

### Bảng `user_roles`

**Lưu gì**: Quan hệ nhiều-nhiều giữa users và roles.

| Cột | Kiểu | Ý nghĩa |
|---|---|---|
| `user_id` | UUID FK → users | User được gán role |
| `role_id` | UUID FK → roles | Role được gán |
| `assigned_at` | TIMESTAMPTZ | Thời điểm gán role |

**Primary key**: `(user_id, role_id)` — composite, không thể gán cùng role 2 lần.

**Dùng ở đâu**: `UserService` (assign/remove/check role), `Admin/Users page` (hiển thị và quản lý roles), `Admin pages` (check `HasRoleAsync("admin")` để authorize).

---

### Bảng `password_resets`

**Lưu gì**: Token reset password — mỗi request "Quên mật khẩu" tạo 1 record.

| Cột | Kiểu | Ý nghĩa |
|---|---|---|
| `id` | UUID PK | Internal ID |
| `user_id` | UUID FK → users | User yêu cầu reset |
| `token_hash` | VARCHAR | SHA256 hash của token — KHÔNG lưu token gốc |
| `expires_at` | TIMESTAMPTZ | Hết hạn sau 1 giờ |
| `used_at` | TIMESTAMPTZ NULL | NULL = chưa dùng, có giá trị = đã dùng (one-time use) |
| `created_at` | TIMESTAMPTZ | Thời điểm tạo |

**Security design**:
- Token gốc chỉ gửi qua email, không lưu DB
- DB chỉ lưu SHA256 hash → nếu DB bị leak, attacker không có token thật
- `used_at` đảm bảo one-time use — dùng xong là vô hiệu hóa ngay

**Dùng ở đâu**: `PasswordResetService` — `InitiateResetAsync()` tạo record, `ValidateTokenAsync()` kiểm tra, `ResetPasswordAsync()` đánh dấu `used_at`.

---

### Sơ Đồ Quan Hệ

```
users (1) ──────────── (N) consents
users (1) ──────────── (N) user_roles ──── (N) roles
users (1) ──────────── (N) password_resets
users (1) ──────────── (N) audit_logs (nullable)
users (1) ──────────── (N) failed_login_attempts (by username, not FK)

clients ─── standalone (không FK đến users)
audit_logs ─── standalone (user_id nullable, không FK)
```

---

## RSA Key Pair — Vai Trò

RSA key pair dùng để **ký và xác minh JWT tokens** (Access Token, ID Token).

- **Private key** (`keys/private.pem`): Chỉ IdP biết. Dùng để **ký** token khi cấp phát.
- **Public key** (`keys/public.pem`): Công khai qua `/.well-known/jwks.json`. Dùng để **verify** token.

```
IdP ký token bằng private key
    ↓
App nhận token
    ↓
App lấy public key từ /.well-known/jwks.json
    ↓
App verify chữ ký → nếu hợp lệ, trust claims trong token
```

Thuật toán: **RS256** (RSA + SHA-256). Asymmetric — chỉ IdP có thể tạo token hợp lệ.

---

## BCrypt — Vai Trò

BCrypt dùng để **hash password** trước khi lưu vào database.

- **Không thể reverse** (one-way hash)
- **Salt tự động** — mỗi hash khác nhau dù cùng password
- **Cost factor** — chậm có chủ đích để chống brute force

```csharp
// Lưu password
var hash = BCrypt.HashPassword("Password123!"); // → "$2a$11$..."

// Verify khi login
var isValid = BCrypt.Verify("Password123!", hash); // → true
```

---

## EF Core + Npgsql — Vai Trò

Entity Framework Core là ORM (Object-Relational Mapper) — cho phép viết C# thay vì SQL.

- **Migrations**: Quản lý schema database theo version
- **LINQ queries**: Tự động parameterized → chống SQL injection
- **DbContext**: Unit of work pattern, transaction management

---

## Tóm Tắt Kiến Trúc Data Flow

```
Request đến API
    │
    ├── Cần check session? → Redis (fast)
    ├── Cần validate token? → Redis blacklist (fast)
    ├── Cần user info? → PostgreSQL
    ├── Cần client info? → PostgreSQL
    └── Cần issue token? → RSA private key sign → JWT
```

---

## Dependency Map

```
OidcIdp.Api (ASP.NET Core)
    ├── → OidcIdp.Domain (interfaces, models)
    └── → OidcIdp.Infrastructure (implementations)
            ├── → PostgreSQL (via EF Core + Npgsql)
            ├── → Redis (via StackExchange.Redis)
            └── → RSA Keys (via Microsoft.IdentityModel.Tokens)
```
