# Hướng Dẫn Tích Hợp OIDC Identity Provider

Tài liệu này dành cho **developer** muốn tích hợp ứng dụng của mình với OIDC IdP này.

> **Phiên bản**: 2.0 — Cập nhật đầy đủ với hướng dẫn chi tiết về Client Types, Scopes, PKCE, SSO, và các ví dụ thực tế.

---

## Mục Lục

1. [Tổng Quan](#tổng-quan)
2. [Khái Niệm Cơ Bản](#khái-niệm-cơ-bản)
3. [Client Types — Confidential vs Public](#client-types)
4. [Scopes và Claims](#scopes-và-claims)
5. [Đăng Ký Client](#đăng-ký-client)
6. [Luồng Authorization Code + PKCE](#luồng-authorization-code--pkce)
7. [Xác Minh ID Token](#xác-minh-id-token)
8. [UserInfo Endpoint](#userinfo-endpoint)
9. [Refresh Token](#refresh-token)
10. [Thu Hồi Token](#thu-hồi-token)
11. [Đăng Xuất](#đăng-xuất)
12. [SSO — Single Sign-On](#sso--single-sign-on)
13. [User Consent Screen](#user-consent-screen)
14. [Ví Dụ Tích Hợp Theo Framework](#ví-dụ-tích-hợp-theo-framework)
15. [Test Nhanh Bằng curl](#test-nhanh-bằng-curl)
16. [Xử Lý Lỗi](#xử-lý-lỗi)
17. [Bảo Mật — Checklist](#bảo-mật--checklist)
18. [Discovery Document](#discovery-document)

---

## Tổng Quan

IdP này triển khai chuẩn **OpenID Connect Core 1.0** trên nền **OAuth 2.0**. Bất kỳ ứng dụng nào hỗ trợ OIDC đều có thể tích hợp.

| | |
|---|---|
| **Base URL (dev)** | `http://localhost:5100` |
| **Discovery URL** | `http://localhost:5100/.well-known/openid-configuration` |
| **Authorization Endpoint** | `http://localhost:5100/oauth2/authorize` |
| **Token Endpoint** | `http://localhost:5100/oauth2/token` |
| **UserInfo Endpoint** | `http://localhost:5100/oauth2/userinfo` |
| **JWKS Endpoint** | `http://localhost:5100/.well-known/jwks.json` |
| **Revocation Endpoint** | `http://localhost:5100/oauth2/revoke` |
| **Registration Endpoint** | `http://localhost:5100/oauth2/register` |
| **Logout Endpoint** | `http://localhost:5100/oauth2/logout` |

---

## Khái Niệm Cơ Bản

Trước khi tích hợp, cần hiểu các khái niệm sau:

### Các thành phần

```
┌─────────────────────────────────────────────────────────────┐
│                    Luồng OIDC tổng quát                      │
│                                                              │
│  User ──► App (RP) ──► IdP (Authorization Server)           │
│                              │                               │
│                              ├── Xác thực user              │
│                              ├── Cấp Authorization Code      │
│                              └── Đổi Code → Tokens           │
│                                                              │
│  Tokens:                                                     │
│  ┌─────────────────────────────────────────────────────┐    │
│  │ Access Token  │ JWT, RS256, TTL 3600s               │    │
│  │ ID Token      │ JWT, RS256, chứa thông tin user     │    │
│  │ Refresh Token │ Opaque string, TTL 30 ngày          │    │
│  └─────────────────────────────────────────────────────┘    │
└─────────────────────────────────────────────────────────────┘
```

### Thuật ngữ

| Thuật ngữ | Ý nghĩa |
|---|---|
| **RP (Relying Party)** | Ứng dụng của bạn — bên tin tưởng vào IdP |
| **IdP (Identity Provider)** | Server này — xác thực user và cấp token |
| **client_id** | ID định danh ứng dụng của bạn (nhận khi đăng ký) |
| **client_secret** | Mật khẩu của ứng dụng (chỉ confidential client) |
| **scope** | Quyền truy cập bạn yêu cầu (`openid profile email`) |
| **Authorization Code** | Mã tạm thời (TTL 10 phút, dùng 1 lần) để đổi lấy tokens |
| **Access Token** | JWT dùng để gọi API được bảo vệ (TTL 3600s) |
| **ID Token** | JWT chứa thông tin nhận dạng user |
| **Refresh Token** | Token dài hạn để lấy Access Token mới |
| **PKCE** | Cơ chế bảo mật bổ sung — bắt buộc cho tất cả client |
| **SSO** | Single Sign-On — đăng nhập 1 lần, dùng nhiều app |

---

## Client Types

Chọn loại client phù hợp với kiến trúc ứng dụng của bạn:

### Confidential Client

Dùng cho ứng dụng có **backend server** — có thể giữ bí mật `client_secret` an toàn.

| Đặc điểm | Chi tiết |
|---|---|
| Có `client_secret` | ✅ Bắt buộc |
| Gửi secret khi đổi token | ✅ Trong form body hoặc Basic Auth header |
| Phù hợp | Node.js, .NET, Java, Python, PHP server-side apps |
| Ví dụ seeded | `confidential-client` / secret: `super-secret-value-for-testing` |

**Khi nào dùng**: Web app có server (Next.js với server components, ASP.NET Core MVC, Django, Laravel...).

### Public Client

Dùng cho ứng dụng **không có backend** — không thể giữ bí mật.

| Đặc điểm | Chi tiết |
|---|---|
| Không có `client_secret` | ✅ Không cần gửi secret |
| PKCE | Bắt buộc (thay thế cho secret) |
| Phù hợp | React SPA, Vue SPA, Angular, React Native, Flutter |
| Ví dụ seeded | `public-spa-client` (không có secret) |

**Khi nào dùng**: SPA chạy hoàn toàn trên browser, mobile app.

### So Sánh

```
Confidential Client (server-side):
  POST /oauth2/token
  grant_type=authorization_code
  &code=...
  &code_verifier=...
  &redirect_uri=...
  &client_id=confidential-client
  &client_secret=super-secret-value-for-testing   ← Gửi secret

Public Client (SPA/mobile):
  POST /oauth2/token
  grant_type=authorization_code
  &code=...
  &code_verifier=...                               ← PKCE thay thế secret
  &redirect_uri=...
  &client_id=public-spa-client
  (không có client_secret)
```

---

## Scopes và Claims

### Scopes có sẵn

| Scope | Bắt buộc? | Mô tả | Claims trả về |
|---|---|---|---|
| `openid` | **Bắt buộc** | Kích hoạt OIDC, nhận ID Token | `sub` (user ID duy nhất) |
| `profile` | Tùy chọn | Thông tin cá nhân | `name`, `given_name`, `family_name`, `picture`, `updated_at` |
| `email` | Tùy chọn | Địa chỉ email | `email`, `email_verified` |
| `offline_access` | Tùy chọn | Nhận Refresh Token | Thêm `refresh_token` trong response |

### Ví dụ scope combinations

```
# Chỉ xác thực (tối thiểu)
scope=openid

# Xác thực + tên + email (phổ biến nhất)
scope=openid profile email

# Xác thực + tên + email + refresh token (cho web app cần session dài)
scope=openid profile email offline_access
```

### Claims trong ID Token

```json
{
  "iss": "http://localhost:5100",        // Issuer — URL của IdP
  "sub": "00000000-0000-0000-0000-000000000001",  // Subject — User ID (UUID)
  "aud": "your-client-id",              // Audience — client_id của bạn
  "exp": 1712345678,                    // Expiration time (Unix timestamp)
  "iat": 1712342078,                    // Issued at (Unix timestamp)
  "nonce": "random-nonce-value"         // Chống replay attack (nếu bạn gửi)
}
```

### Claims từ UserInfo Endpoint

Khi gọi `GET /oauth2/userinfo` với Access Token có scope `profile email`:

```json
{
  "sub": "00000000-0000-0000-0000-000000000001",
  "name": "Alice Smith",
  "given_name": "Alice",
  "family_name": "Smith",
  "picture": "https://example.com/avatar.jpg",
  "updated_at": "1712342078",
  "email": "alice@example.com",
  "email_verified": true
}
```

> **Lưu ý**: `sub` là User ID dạng UUID — dùng để định danh user trong hệ thống của bạn. Không bao giờ thay đổi, ngay cả khi user đổi email.

### Scope và `allowed_scopes` của Client

Khi đăng ký client, bạn khai báo `allowedScopes` — danh sách scope tối đa client được phép yêu cầu. Nếu authorization request yêu cầu scope ngoài danh sách này, request sẽ bị từ chối với lỗi `invalid_scope`.

```
Client đăng ký với allowedScopes: ["openid", "profile", "email"]
→ Có thể yêu cầu: openid, profile, email (hoặc tổ hợp)
→ KHÔNG thể yêu cầu: offline_access (không trong danh sách)
```

---

---

## Đăng Ký Client

Trước tiên, đăng ký ứng dụng của bạn với IdP để nhận `client_id`.

### Đăng ký Confidential Client

```bash
curl -X POST http://localhost:5100/oauth2/register \
  -H "Content-Type: application/json" \
  -d '{
    "clientName": "My Web App",
    "redirectUris": [
      "https://myapp.com/auth/callback",
      "https://myapp.com/auth/silent-renew"
    ],
    "clientType": "confidential",
    "allowedScopes": ["openid", "profile", "email", "offline_access"],
    "grantTypes": ["authorization_code", "refresh_token"]
  }'
```

**Response:**
```json
{
  "clientId": "a1b2c3d4-e5f6-7890-abcd-ef1234567890",
  "clientSecret": "Kx9mP2nQ7rT4vW1yZ8bD3fH6jL0sU5eA",
  "clientName": "My Web App",
  "clientType": "confidential",
  "redirectUris": ["https://myapp.com/auth/callback", "https://myapp.com/auth/silent-renew"],
  "allowedScopes": ["openid", "profile", "email", "offline_access"]
}
```

> ⚠️ **Quan trọng**: `clientSecret` chỉ được trả về **một lần duy nhất** khi đăng ký. Lưu ngay vào environment variable — không thể lấy lại sau này.

### Đăng ký Public Client (SPA/Mobile)

```bash
curl -X POST http://localhost:5100/oauth2/register \
  -H "Content-Type: application/json" \
  -d '{
    "clientName": "My React SPA",
    "redirectUris": [
      "http://localhost:3000/callback"
    ],
    "clientType": "public",
    "allowedScopes": ["openid", "profile", "email"]
  }'
```

**Response:**
```json
{
  "clientId": "b2c3d4e5-f6a7-8901-bcde-f12345678901",
  "clientSecret": null,
  "clientName": "My React SPA",
  "clientType": "public",
  "redirectUris": ["http://localhost:3000/callback"],
  "allowedScopes": ["openid", "profile", "email"]
}
```

### Clients có sẵn (sau khi seed)

Sau khi chạy `curl http://localhost:5100/dev/seed`, có 2 client sẵn để test:

| client_id | client_secret | Type | Allowed Scopes | Redirect URIs | Consent |
|---|---|---|---|---|---|
| `confidential-client` | `super-secret-value-for-testing` | confidential | openid, profile, email, offline_access | https://app.example.com/callback | First-party (bỏ qua) |
| `public-spa-client` | _(không có)_ | public | openid, profile, email | http://localhost:3000/callback | Third-party (yêu cầu) |

| Trường | Bắt buộc | Mô tả |
|---|---|---|
| `clientName` | ✅ | Tên hiển thị của ứng dụng |
| `redirectUris` | ✅ | Danh sách URI được phép redirect về (whitelist) |
| `clientType` | ✅ | `"confidential"` hoặc `"public"` |
| `allowedScopes` | Tùy chọn | Mặc định: `["openid"]` |
| `grantTypes` | Tùy chọn | Mặc định: `["authorization_code"]` |

---

---

## Luồng Authorization Code + PKCE

Đây là luồng duy nhất được hỗ trợ. PKCE bắt buộc cho tất cả client types.

### Tổng quan luồng

```
1. App tạo code_verifier (random) và code_challenge = SHA256(code_verifier)
2. App redirect user → GET /oauth2/authorize?...&code_challenge=...
3. IdP hiển thị trang đăng nhập (hoặc dùng SSO session có sẵn)
4. User đăng nhập thành công
5. Nếu client là third-party và user chưa đồng ý → IdP hiển thị Consent Screen
6. User đồng ý (hoặc client là first-party) → IdP redirect về redirect_uri?code=AUTH_CODE&state=...
7. App gửi POST /oauth2/token với code + code_verifier
8. IdP xác minh PKCE, trả về { access_token, id_token, refresh_token }
```

### Bước 1 — Tạo PKCE

**JavaScript/TypeScript:**
```typescript
// Tạo code_verifier (random string 43-128 ký tự)
function generateCodeVerifier(): string {
  const array = new Uint8Array(32);
  crypto.getRandomValues(array);
  return btoa(String.fromCharCode(...array))
    .replace(/\+/g, '-').replace(/\//g, '_').replace(/=/g, '');
}

// Tạo code_challenge = BASE64URL(SHA256(code_verifier))
async function generateCodeChallenge(verifier: string): Promise<string> {
  const encoder = new TextEncoder();
  const data = encoder.encode(verifier);
  const digest = await crypto.subtle.digest('SHA-256', data);
  return btoa(String.fromCharCode(...new Uint8Array(digest)))
    .replace(/\+/g, '-').replace(/\//g, '_').replace(/=/g, '');
}

// Sử dụng
const codeVerifier = generateCodeVerifier();
const codeChallenge = await generateCodeChallenge(codeVerifier);
sessionStorage.setItem('pkce_code_verifier', codeVerifier); // Lưu để dùng ở bước đổi token
```

**C#:**
```csharp
using System.Security.Cryptography;
using System.Text;

string GenerateCodeVerifier()
{
    var bytes = RandomNumberGenerator.GetBytes(32);
    return Convert.ToBase64String(bytes)
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

string GenerateCodeChallenge(string verifier)
{
    var bytes = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
    return Convert.ToBase64String(bytes)
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
```

**Python:**
```python
import secrets, hashlib, base64

def generate_code_verifier():
    return secrets.token_urlsafe(32)

def generate_code_challenge(verifier: str) -> str:
    digest = hashlib.sha256(verifier.encode('ascii')).digest()
    return base64.urlsafe_b64encode(digest).rstrip(b'=').decode()
```

### Bước 2 — Redirect đến Authorization Endpoint

```
GET http://localhost:5100/oauth2/authorize
  ?response_type=code
  &client_id=YOUR_CLIENT_ID
  &redirect_uri=YOUR_REDIRECT_URI
  &scope=openid profile email
  &state=RANDOM_STATE_VALUE
  &nonce=RANDOM_NONCE_VALUE
  &code_challenge=CODE_CHALLENGE
  &code_challenge_method=S256
```

**Tham số chi tiết:**

| Tham số | Bắt buộc | Mô tả |
|---|---|---|
| `response_type` | ✅ | Luôn là `code` |
| `client_id` | ✅ | `client_id` nhận khi đăng ký |
| `redirect_uri` | ✅ | Phải khớp chính xác với một URI trong danh sách đã đăng ký |
| `scope` | ✅ | Tối thiểu `openid`. Các scope cách nhau bằng dấu cách |
| `state` | Khuyến nghị | Random string để chống CSRF. IdP trả về nguyên vẹn |
| `nonce` | Khuyến nghị | Random string để chống replay attack. Nhúng vào ID Token |
| `code_challenge` | ✅ | BASE64URL(SHA256(code_verifier)) |
| `code_challenge_method` | ✅ | Luôn là `S256` |

**JavaScript:**
```javascript
function startLogin(clientId, redirectUri) {
  const state = crypto.randomUUID();
  const nonce = crypto.randomUUID();

  // Lưu để validate sau
  sessionStorage.setItem('oauth_state', state);
  sessionStorage.setItem('oauth_nonce', nonce);

  const params = new URLSearchParams({
    response_type: 'code',
    client_id: clientId,
    redirect_uri: redirectUri,
    scope: 'openid profile email',
    state,
    nonce,
    code_challenge: codeChallenge,   // từ bước 1
    code_challenge_method: 'S256',
  });

  window.location.href = `http://localhost:5100/oauth2/authorize?${params}`;
}
```

> **SSO**: Nếu user đã có session hợp lệ tại IdP (cookie `oidc_session`), IdP sẽ **bỏ qua trang đăng nhập** và redirect về app ngay lập tức với authorization code.

### Bước 3 — Xử lý Callback

Sau khi user đăng nhập, IdP redirect về `redirect_uri?code=AUTH_CODE&state=STATE`:

```javascript
// Tại trang callback (ví dụ: /callback)
const params = new URLSearchParams(window.location.search);
const code = params.get('code');
const state = params.get('state');
const error = params.get('error');

// Kiểm tra lỗi
if (error) {
  console.error('Auth error:', error, params.get('error_description'));
  return;
}

// Validate state để chống CSRF
const savedState = sessionStorage.getItem('oauth_state');
if (state !== savedState) {
  throw new Error('State mismatch — possible CSRF attack');
}

const codeVerifier = sessionStorage.getItem('pkce_code_verifier');
// → Tiếp tục đổi code lấy tokens
```

### Bước 4 — Đổi Code Lấy Tokens

**Public Client (không có secret):**
```javascript
async function exchangeCode(code, codeVerifier, clientId, redirectUri) {
  const response = await fetch('http://localhost:5100/oauth2/token', {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({
      grant_type: 'authorization_code',
      code,
      code_verifier: codeVerifier,
      redirect_uri: redirectUri,
      client_id: clientId,
      // Không có client_secret
    }),
  });

  if (!response.ok) {
    const err = await response.json();
    throw new Error(`${err.error}: ${err.error_description}`);
  }

  return response.json();
  // { access_token, id_token, refresh_token?, token_type: "Bearer", expires_in: 3600 }
}
```

**Confidential Client (có secret):**
```javascript
async function exchangeCode(code, codeVerifier, clientId, clientSecret, redirectUri) {
  const response = await fetch('http://localhost:5100/oauth2/token', {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({
      grant_type: 'authorization_code',
      code,
      code_verifier: codeVerifier,
      redirect_uri: redirectUri,
      client_id: clientId,
      client_secret: clientSecret,   // ← Thêm secret
    }),
  });
  return response.json();
}
```

**C# (HttpClient):**
```csharp
var form = new Dictionary<string, string>
{
    ["grant_type"] = "authorization_code",
    ["code"] = code,
    ["code_verifier"] = codeVerifier,
    ["redirect_uri"] = redirectUri,
    ["client_id"] = clientId,
    // Confidential client thêm:
    // ["client_secret"] = clientSecret,
};

var response = await httpClient.PostAsync(
    "http://localhost:5100/oauth2/token",
    new FormUrlEncodedContent(form));

var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>();
// tokens.AccessToken, tokens.IdToken, tokens.RefreshToken, tokens.ExpiresIn
```

**Token Response:**
```json
{
  "access_token": "eyJhbGciOiJSUzI1NiIsInR5cCI6IkpXVCJ9...",
  "id_token": "eyJhbGciOiJSUzI1NiIsInR5cCI6IkpXVCJ9...",
  "refresh_token": "opaque-refresh-token-string",
  "token_type": "Bearer",
  "expires_in": 3600
}
```

> `refresh_token` chỉ có trong response nếu scope bao gồm `offline_access`.

---

---

## Xác Minh ID Token

**Luôn xác minh chữ ký** trước khi tin tưởng bất kỳ claim nào trong ID Token.

### Lấy Public Key từ JWKS

```bash
curl http://localhost:5100/.well-known/jwks.json
```

```json
{
  "keys": [{
    "kty": "RSA",
    "use": "sig",
    "kid": "key-id",
    "alg": "RS256",
    "n": "...",
    "e": "AQAB"
  }]
}
```

### Xác minh bằng JavaScript (`jose` library)

```bash
npm install jose
```

```javascript
import { createRemoteJWKSet, jwtVerify } from 'jose';

const JWKS = createRemoteJWKSet(
  new URL('http://localhost:5100/.well-known/jwks.json')
);

async function verifyIdToken(idToken, clientId, expectedNonce) {
  const { payload } = await jwtVerify(idToken, JWKS, {
    issuer: 'http://localhost:5100',
    audience: clientId,
  });

  // Validate nonce để chống replay attack
  if (expectedNonce && payload.nonce !== expectedNonce) {
    throw new Error('Nonce mismatch — possible replay attack');
  }

  return payload;
  // { sub, iss, aud, exp, iat, nonce }
}

// Sử dụng
const payload = await verifyIdToken(
  idToken,
  'your-client-id',
  sessionStorage.getItem('oauth_nonce')
);
const userId = payload.sub; // UUID của user
```

### Xác minh bằng C#

```csharp
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;

async Task<ClaimsPrincipal> VerifyIdToken(string idToken, string clientId)
{
    var jwksJson = await httpClient.GetStringAsync(
        "http://localhost:5100/.well-known/jwks.json");
    var jwks = new JsonWebKeySet(jwksJson);

    var handler = new JwtSecurityTokenHandler();
    handler.InboundClaimTypeMap.Clear(); // Giữ nguyên claim names

    var validationParams = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = "http://localhost:5100",
        ValidateAudience = true,
        ValidAudience = clientId,
        ValidateLifetime = true,
        IssuerSigningKeys = jwks.Keys,
        ClockSkew = TimeSpan.Zero,
    };

    var principal = handler.ValidateToken(idToken, validationParams, out _);
    var userId = principal.FindFirst("sub")?.Value; // UUID của user
    return principal;
}
```

---

## UserInfo Endpoint

Gọi endpoint này để lấy thông tin profile của user sau khi có Access Token.

```
GET /oauth2/userinfo
Authorization: Bearer ACCESS_TOKEN
```

**JavaScript:**
```javascript
async function getUserInfo(accessToken) {
  const response = await fetch('http://localhost:5100/oauth2/userinfo', {
    headers: { Authorization: `Bearer ${accessToken}` },
  });

  if (response.status === 401) {
    // Token hết hạn hoặc bị revoke → cần refresh hoặc login lại
    throw new Error('Token invalid or expired');
  }

  return response.json();
}

const userInfo = await getUserInfo(accessToken);
// userInfo.sub          → User ID (UUID)
// userInfo.given_name   → Tên (nếu scope profile)
// userInfo.family_name  → Họ (nếu scope profile)
// userInfo.email        → Email (nếu scope email)
// userInfo.email_verified → boolean (nếu scope email)
```

**Claims trả về theo scope:**

| Scope trong Access Token | Claims trả về |
|---|---|
| `openid` | `sub` |
| `openid profile` | `sub`, `name`, `given_name`, `family_name`, `picture`, `updated_at` |
| `openid email` | `sub`, `email`, `email_verified` |
| `openid profile email` | Tất cả claims trên |

> `sub` luôn được trả về bất kể scope nào.

---

## Refresh Token

Access Token hết hạn sau **3600 giây** (1 giờ). Dùng Refresh Token để lấy token mới mà không cần user đăng nhập lại.

> **Yêu cầu**: Scope phải bao gồm `offline_access` khi authorization request.

```javascript
async function refreshTokens(refreshToken, clientId, clientSecret = null) {
  const body = new URLSearchParams({
    grant_type: 'refresh_token',
    refresh_token: refreshToken,
    client_id: clientId,
  });

  // Confidential client thêm secret
  if (clientSecret) body.append('client_secret', clientSecret);

  const response = await fetch('http://localhost:5100/oauth2/token', {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body,
  });

  if (!response.ok) {
    const err = await response.json();
    if (err.error === 'invalid_grant') {
      // Refresh token hết hạn hoặc bị revoke → yêu cầu đăng nhập lại
      redirectToLogin();
    }
    throw new Error(err.error_description);
  }

  const tokens = await response.json();
  // QUAN TRỌNG: Lưu refresh_token MỚI — token cũ đã bị vô hiệu hóa
  saveTokens(tokens);
  return tokens;
}
```

> ⚠️ **Refresh Token Rotation**: Mỗi lần refresh, bạn nhận được **refresh token mới**. Token cũ bị vô hiệu hóa ngay lập tức. Luôn lưu token mới nhất.

---

## Thu Hồi Token

Thu hồi Access Token hoặc Refresh Token (RFC 7009). Luôn trả về HTTP 200 (idempotent).

```javascript
async function revokeToken(token, clientId, tokenTypeHint = 'access_token') {
  await fetch('http://localhost:5100/oauth2/revoke', {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({
      token,
      token_type_hint: tokenTypeHint, // 'access_token' hoặc 'refresh_token'
      client_id: clientId,
    }),
  });
  // Luôn trả về 200 — kể cả token đã bị revoke trước đó
}

// Thu hồi khi đăng xuất
await revokeToken(accessToken, clientId, 'access_token');
await revokeToken(refreshToken, clientId, 'refresh_token');
```

> Khi revoke Refresh Token, tất cả Access Token được cấp từ Refresh Token đó cũng bị revoke (cascade).

---

## Đăng Xuất

```javascript
async function logout(accessToken, refreshToken, clientId) {
  // 1. Revoke tokens
  await revokeToken(accessToken, clientId, 'access_token');
  if (refreshToken) await revokeToken(refreshToken, clientId, 'refresh_token');

  // 2. Gọi logout endpoint để xóa SSO session tại IdP
  await fetch('http://localhost:5100/oauth2/logout', {
    method: 'POST',
    headers: { Authorization: `Bearer ${accessToken}` },
    credentials: 'include', // Gửi session cookie để IdP xóa session
  });

  // 3. Xóa tokens local
  localStorage.removeItem('access_token');
  localStorage.removeItem('refresh_token');
  sessionStorage.clear();

  // 4. Redirect về trang chủ
  window.location.href = '/';
}
```

---

## SSO — Single Sign-On

SSO cho phép user đăng nhập một lần tại IdP và truy cập nhiều ứng dụng mà không cần đăng nhập lại.

### Cách hoạt động

```
1. User đăng nhập vào App A → IdP tạo SSO session (cookie oidc_session, TTL 8h)
2. User mở App B → App B redirect về /oauth2/authorize
3. IdP kiểm tra cookie oidc_session → còn hợp lệ
4. IdP cấp authorization code ngay → redirect về App B
5. App B đổi code lấy tokens → User đã đăng nhập vào App B (không cần nhập password)
```

### Điều kiện để SSO hoạt động

- User phải dùng **cùng browser** (cookie được lưu trong browser)
- Cookie `oidc_session` chưa hết hạn (TTL 8 giờ)
- App phải redirect về đúng `redirect_uri` đã đăng ký

### Kiểm tra SSO trong app

```javascript
// Khi app khởi động, thử silent login trước
async function trySilentLogin(clientId, redirectUri) {
  // Redirect về IdP — nếu có SSO session, sẽ redirect về ngay với code
  // Nếu không có session, IdP hiển thị trang đăng nhập
  startLogin(clientId, redirectUri);
}
```

### Login Portal (Pre-authentication)

User có thể đăng nhập trực tiếp vào IdP trước khi mở bất kỳ app nào:

```
1. User mở http://localhost:5100/Login
2. Đăng nhập → IdP tạo SSO session
3. User mở App A → App A redirect về /oauth2/authorize
4. IdP thấy SSO session → cấp code ngay, không hỏi lại
```

---

## User Consent Screen

Khi ứng dụng của bạn là **third-party** (không phải ứng dụng nội bộ), IdP sẽ hiển thị màn hình xin cấp phép trước khi cấp Authorization Code — tương tự Google OAuth consent screen.

### First-party vs Third-party

| Loại | `require_consent` | Hành vi |
|---|---|---|
| **First-party** | `false` | Bỏ qua consent screen — cấp code ngay sau khi đăng nhập |
| **Third-party** | `true` (mặc định) | Hiển thị consent screen nếu user chưa đồng ý |

Mặc định, tất cả client mới đăng ký đều là **third-party** (`require_consent = true`). Admin có thể thay đổi tại `/Admin/Clients`.

### Luồng Third-party (có Consent Screen)

```
1. App redirect → /oauth2/authorize → /Login
2. User đăng nhập thành công
3. IdP kiểm tra: client.require_consent = true?
   └─ Có → CheckConsentAsync(userId, clientId, scopes)
      ├─ Chưa đồng ý → Redirect /Consent (hiển thị consent screen)
      │     User nhấn "Cho phép" → SaveConsent → Issue code → Redirect về app
      │     User nhấn "Từ chối" → Redirect về redirect_uri?error=access_denied
      └─ Đã đồng ý đủ scopes → Issue code ngay (không hỏi lại)
   └─ Không (first-party) → Issue code ngay
```

### Incremental Consent

Nếu user đã đồng ý với `openid profile` trước đó, và app yêu cầu thêm `email`, consent screen chỉ hỏi về `email` — không hỏi lại các scope đã đồng ý.

### Xử lý `access_denied` trong App

Khi user từ chối consent, IdP redirect về:
```
redirect_uri?error=access_denied&error_description=User+denied+access&state=...
```

```javascript
// Tại trang callback
const error = new URLSearchParams(window.location.search).get('error');
if (error === 'access_denied') {
  // User từ chối — thông báo và cho phép thử lại
  showMessage('Bạn đã từ chối quyền truy cập. Vui lòng thử lại và nhấn "Cho phép".');
  return;
}
```

### Scope Descriptions hiển thị trên Consent Screen

| Scope | Mô tả hiển thị |
|---|---|
| `openid` | Xác minh danh tính của bạn |
| `profile` | Xem thông tin cá nhân (tên, ảnh đại diện) |
| `email` | Xem địa chỉ email của bạn |
| `offline_access` | Duy trì quyền truy cập khi bạn không online |

### Cấu hình `require_consent` qua Admin UI

Admin có thể bật/tắt consent screen cho từng client tại `/Admin/Clients`:
- **First-party** (badge xanh): `require_consent = false` — bỏ qua consent
- **Third-party** (badge vàng): `require_consent = true` — yêu cầu consent

---

## Ví Dụ Tích Hợp Theo Framework

### Next.js (App Router) — dùng `next-auth`

```bash
npm install next-auth
```

```typescript
// app/api/auth/[...nextauth]/route.ts
import NextAuth from 'next-auth';

const handler = NextAuth({
  providers: [
    {
      id: 'oidc-idp',
      name: 'My IdP',
      type: 'oauth',
      wellKnown: 'http://localhost:5100/.well-known/openid-configuration',
      clientId: process.env.CLIENT_ID,
      clientSecret: process.env.CLIENT_SECRET,  // Chỉ cho confidential client
      authorization: { params: { scope: 'openid profile email offline_access' } },
      idToken: true,
      checks: ['pkce', 'state', 'nonce'],
      profile(profile) {
        return {
          id: profile.sub,
          name: `${profile.given_name} ${profile.family_name}`.trim(),
          email: profile.email,
          image: profile.picture,
        };
      },
    },
  ],
  callbacks: {
    async jwt({ token, account }) {
      if (account) {
        token.accessToken = account.access_token;
        token.refreshToken = account.refresh_token;
        token.expiresAt = account.expires_at;
      }
      return token;
    },
    async session({ session, token }) {
      session.accessToken = token.accessToken;
      return session;
    },
  },
});

export { handler as GET, handler as POST };
```

```env
# .env.local
CLIENT_ID=confidential-client
CLIENT_SECRET=super-secret-value-for-testing
NEXTAUTH_SECRET=any-random-32-char-string
NEXTAUTH_URL=http://localhost:3000
```

```tsx
// Sử dụng trong component
import { useSession, signIn, signOut } from 'next-auth/react';

export default function Page() {
  const { data: session } = useSession();

  if (!session) return <button onClick={() => signIn('oidc-idp')}>Đăng nhập</button>;

  return (
    <div>
      <p>Xin chào, {session.user?.name}</p>
      <button onClick={() => signOut()}>Đăng xuất</button>
    </div>
  );
}
```

---

### React SPA — dùng `oidc-client-ts`

```bash
npm install oidc-client-ts react-oidc-context
```

```typescript
// src/auth/config.ts
import { UserManager, WebStorageStateStore } from 'oidc-client-ts';

export const userManager = new UserManager({
  authority: 'http://localhost:5100',
  client_id: 'public-spa-client',          // Public client — không có secret
  redirect_uri: 'http://localhost:3000/callback',
  post_logout_redirect_uri: 'http://localhost:3000',
  response_type: 'code',
  scope: 'openid profile email',           // Không có offline_access vì public client
  userStore: new WebStorageStateStore({ store: window.localStorage }),
  // PKCE được tự động xử lý bởi thư viện
});
```

```tsx
// src/main.tsx
import { AuthProvider } from 'react-oidc-context';
import { userManager } from './auth/config';

function App() {
  return (
    <AuthProvider userManager={userManager}>
      <MyApp />
    </AuthProvider>
  );
}
```

```tsx
// src/components/MyApp.tsx
import { useAuth } from 'react-oidc-context';

function MyApp() {
  const auth = useAuth();

  if (auth.isLoading) return <div>Loading...</div>;
  if (auth.error) return <div>Error: {auth.error.message}</div>;

  if (!auth.isAuthenticated) {
    return <button onClick={() => auth.signinRedirect()}>Đăng nhập</button>;
  }

  return (
    <div>
      <p>Xin chào, {auth.user?.profile.given_name}</p>
      <p>Email: {auth.user?.profile.email}</p>
      <p>User ID: {auth.user?.profile.sub}</p>
      <button onClick={() => auth.signoutRedirect()}>Đăng xuất</button>
    </div>
  );
}
```

---

### ASP.NET Core Web App

```csharp
// Program.cs
builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
})
.AddCookie()
.AddOpenIdConnect(options =>
{
    options.Authority = "http://localhost:5100";
    options.ClientId = "confidential-client";
    options.ClientSecret = "super-secret-value-for-testing";
    options.ResponseType = "code";
    options.Scope.Clear();
    options.Scope.Add("openid");
    options.Scope.Add("profile");
    options.Scope.Add("email");
    options.Scope.Add("offline_access");
    options.SaveTokens = true;
    options.GetClaimsFromUserInfoEndpoint = true;
    options.RequireHttpsMetadata = false; // Chỉ cho development
    options.UsePkce = true;               // Bật PKCE
    options.MapInboundClaims = false;     // Giữ nguyên claim names
});

app.UseAuthentication();
app.UseAuthorization();
```

```csharp
// Controller
[Authorize]
public class HomeController : Controller
{
    public IActionResult Index()
    {
        var userId = User.FindFirst("sub")?.Value;
        var email = User.FindFirst("email")?.Value;
        var givenName = User.FindFirst("given_name")?.Value;
        var accessToken = HttpContext.GetTokenAsync("access_token").Result;
        return View();
    }
}
```

---

### Python (Flask) — dùng `authlib`

```bash
pip install authlib flask requests
```

```python
from flask import Flask, redirect, url_for, session, jsonify
from authlib.integrations.flask_client import OAuth

app = Flask(__name__)
app.secret_key = 'your-flask-secret-key'

oauth = OAuth(app)
oidc = oauth.register(
    name='oidc',
    server_metadata_url='http://localhost:5100/.well-known/openid-configuration',
    client_id='confidential-client',
    client_secret='super-secret-value-for-testing',
    client_kwargs={
        'scope': 'openid profile email',
        'code_challenge_method': 'S256',  # Bật PKCE
    },
)

@app.route('/login')
def login():
    redirect_uri = url_for('callback', _external=True)
    return oidc.authorize_redirect(redirect_uri)

@app.route('/callback')
def callback():
    token = oidc.authorize_access_token()
    userinfo = token.get('userinfo')
    session['user'] = {
        'id': userinfo['sub'],
        'name': userinfo.get('name'),
        'email': userinfo.get('email'),
    }
    return redirect('/')

@app.route('/profile')
def profile():
    if 'user' not in session:
        return redirect('/login')
    return jsonify(session['user'])

@app.route('/logout')
def logout():
    session.pop('user', None)
    return redirect('/')
```

---

### Node.js (Express) — dùng `openid-client`

```bash
npm install openid-client express express-session
```

```javascript
const { Issuer, generators } = require('openid-client');
const express = require('express');
const session = require('express-session');

const app = express();
app.use(session({ secret: 'your-secret', resave: false, saveUninitialized: false }));

let client;

async function initOidc() {
  const issuer = await Issuer.discover('http://localhost:5100');
  client = new issuer.Client({
    client_id: 'confidential-client',
    client_secret: 'super-secret-value-for-testing',
    redirect_uris: ['http://localhost:3000/callback'],
    response_types: ['code'],
  });
}

app.get('/login', (req, res) => {
  const codeVerifier = generators.codeVerifier();
  const codeChallenge = generators.codeChallenge(codeVerifier);
  const state = generators.state();
  const nonce = generators.nonce();

  req.session.codeVerifier = codeVerifier;
  req.session.state = state;
  req.session.nonce = nonce;

  const authUrl = client.authorizationUrl({
    scope: 'openid profile email',
    state,
    nonce,
    code_challenge: codeChallenge,
    code_challenge_method: 'S256',
  });

  res.redirect(authUrl);
});

app.get('/callback', async (req, res) => {
  const params = client.callbackParams(req);
  const tokenSet = await client.callback(
    'http://localhost:3000/callback',
    params,
    {
      code_verifier: req.session.codeVerifier,
      state: req.session.state,
      nonce: req.session.nonce,
    }
  );

  const userinfo = await client.userinfo(tokenSet.access_token);
  req.session.user = userinfo;
  res.redirect('/profile');
});

app.get('/profile', (req, res) => {
  if (!req.session.user) return res.redirect('/login');
  res.json(req.session.user);
});

initOidc().then(() => app.listen(3000));
```

---

## Test Nhanh Bằng curl

Dùng client có sẵn sau khi seed (`public-spa-client`):

```bash
BASE=http://localhost:5100

# Bước 0: Seed data (chỉ cần 1 lần)
curl $BASE/dev/seed

# Bước 1: Tạo PKCE
CODE_VERIFIER=$(openssl rand -base64 32 | tr -d '=+/' | head -c 43)
CODE_CHALLENGE=$(echo -n "$CODE_VERIFIER" | openssl dgst -sha256 -binary | openssl base64 | tr -d '=' | tr '+/' '-_')
STATE=$(openssl rand -hex 16)

echo "code_verifier: $CODE_VERIFIER"
echo "code_challenge: $CODE_CHALLENGE"

# Bước 2: Lấy authorization code (login)
# Gửi credentials trực tiếp qua API (dùng cho testing)
LOCATION=$(curl -s -o /dev/null -w "%{redirect_url}" -X POST \
  "$BASE/oauth2/authorize/login" \
  -H "Content-Type: application/x-www-form-urlencoded" \
  -d "username=alice&password=Password123!&client_id=public-spa-client&redirect_uri=http://localhost:3000/callback&scope=openid+profile+email&state=$STATE&code_challenge=$CODE_CHALLENGE&code_challenge_method=S256")

echo "Redirect: $LOCATION"

# Trích xuất code từ redirect URL
CODE=$(echo "$LOCATION" | grep -oP 'code=\K[^&]+')
echo "Code: $CODE"

# Bước 3: Đổi code lấy tokens
TOKENS=$(curl -s -X POST "$BASE/oauth2/token" \
  -H "Content-Type: application/x-www-form-urlencoded" \
  -d "grant_type=authorization_code&code=$CODE&code_verifier=$CODE_VERIFIER&redirect_uri=http://localhost:3000/callback&client_id=public-spa-client")

echo "Tokens: $TOKENS"

ACCESS_TOKEN=$(echo $TOKENS | python3 -c "import sys,json; print(json.load(sys.stdin)['access_token'])")

# Bước 4: Gọi UserInfo
curl -s "$BASE/oauth2/userinfo" \
  -H "Authorization: Bearer $ACCESS_TOKEN" | python3 -m json.tool

# Bước 5: Revoke token
curl -s -X POST "$BASE/oauth2/revoke" \
  -H "Content-Type: application/x-www-form-urlencoded" \
  -d "token=$ACCESS_TOKEN&token_type_hint=access_token&client_id=public-spa-client"
```

**Test với confidential client:**
```bash
# Đổi code lấy tokens (thêm client_secret)
curl -s -X POST "$BASE/oauth2/token" \
  -H "Content-Type: application/x-www-form-urlencoded" \
  -d "grant_type=authorization_code&code=$CODE&code_verifier=$CODE_VERIFIER&redirect_uri=https://app.example.com/callback&client_id=confidential-client&client_secret=super-secret-value-for-testing"
```

---

## Xử Lý Lỗi

### Định dạng lỗi chuẩn (RFC 6749)

```json
{
  "error": "invalid_grant",
  "error_description": "Authorization code has already been used"
}
```

### Bảng mã lỗi

| HTTP | error | Nguyên nhân | Xử lý |
|---|---|---|---|
| 400 | `invalid_grant` | Code đã dùng, PKCE sai, redirect_uri không khớp, refresh token hết hạn | Redirect về login |
| 400 | `invalid_client` | `client_id` không tồn tại hoặc `client_secret` sai | Kiểm tra config |
| 400 | `invalid_client_metadata` | Thiếu `clientName` hoặc `redirectUris` khi đăng ký | Thêm trường bắt buộc |
| 400 | `invalid_scope` | Scope không nằm trong `allowedScopes` của client | Kiểm tra scope |
| 400 | `unsupported_grant_type` | `grant_type` không phải `authorization_code` hoặc `refresh_token` | Sửa grant_type |
| 401 | `invalid_token` | Access token hết hạn, bị revoke, hoặc malformed | Refresh token hoặc login lại |
| 401 | `account_locked` | Đăng nhập sai >= 5 lần trong 10 phút | Chờ 15 phút |
| 302 | `access_denied` | User từ chối consent screen | Thông báo cho user, cho phép thử lại |
| 429 | _(header)_ | Vượt rate limit (100 req/60s per IP) | Xem `Retry-After` header |
| 500 | `server_error` | Lỗi server nội bộ | Retry sau |

### Xử lý lỗi trong JavaScript

```javascript
async function handleTokenExchange(code, codeVerifier, clientId, redirectUri) {
  const response = await fetch('http://localhost:5100/oauth2/token', {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ grant_type: 'authorization_code', code, code_verifier: codeVerifier, redirect_uri: redirectUri, client_id: clientId }),
  });

  if (!response.ok) {
    const err = await response.json();
    switch (err.error) {
      case 'invalid_grant':
        // Code hết hạn (10 phút) hoặc đã dùng → bắt đầu lại
        window.location.href = '/login';
        break;
      case 'invalid_client':
        console.error('Client configuration error:', err.error_description);
        break;
      default:
        throw new Error(`${err.error}: ${err.error_description}`);
    }
    return;
  }

  return response.json();
}

// Xử lý lỗi từ callback URL
const error = new URLSearchParams(window.location.search).get('error');
if (error === 'access_denied') {
  alert('Bạn đã từ chối quyền truy cập.');
} else if (error) {
  console.error('Auth error:', error);
}
```

---

## Bảo Mật — Checklist

- [ ] **Validate `state`** — So sánh với giá trị đã lưu trước khi xử lý callback (chống CSRF)
- [ ] **Validate `nonce`** — So sánh với giá trị trong ID Token (chống replay attack)
- [ ] **Xác minh chữ ký JWT** — Luôn dùng JWKS, không decode thô
- [ ] **Validate `iss`** — Phải là `http://localhost:5100` (hoặc domain production)
- [ ] **Validate `aud`** — Phải là `client_id` của bạn
- [ ] **Lưu `client_secret` an toàn** — Environment variable, không hardcode, không commit lên git
- [ ] **Dùng HTTPS** — Bắt buộc trong production
- [ ] **Lưu tokens an toàn** — `httpOnly` cookie thay vì `localStorage` (chống XSS)
- [ ] **Implement token refresh** — Refresh trước khi hết hạn, không đợi 401
- [ ] **Lưu refresh token mới** — Sau mỗi lần refresh, token cũ bị vô hiệu hóa ngay
- [ ] **Revoke tokens khi logout** — Gọi `/oauth2/revoke` cho cả access và refresh token
- [ ] **Validate `redirect_uri`** — Phải khớp chính xác với URI đã đăng ký

---

## Discovery Document

Tất cả thông tin cấu hình có thể lấy tự động — hầu hết OIDC libraries chỉ cần `authority` URL:

```bash
curl http://localhost:5100/.well-known/openid-configuration | python3 -m json.tool
```

```json
{
  "issuer": "https://localhost:5001",
  "authorization_endpoint": "https://localhost:5001/oauth2/authorize",
  "token_endpoint": "https://localhost:5001/oauth2/token",
  "userinfo_endpoint": "https://localhost:5001/oauth2/userinfo",
  "jwks_uri": "https://localhost:5001/.well-known/jwks.json",
  "revocation_endpoint": "https://localhost:5001/oauth2/revoke",
  "registration_endpoint": "https://localhost:5001/oauth2/register",
  "end_session_endpoint": "https://localhost:5001/oauth2/logout",
  "response_types_supported": ["code"],
  "subject_types_supported": ["public"],
  "id_token_signing_alg_values_supported": ["RS256"],
  "scopes_supported": ["openid", "profile", "email", "offline_access"],
  "token_endpoint_auth_methods_supported": ["client_secret_basic", "client_secret_post", "none"],
  "grant_types_supported": ["authorization_code", "refresh_token"],
  "claims_supported": ["sub", "iss", "aud", "exp", "iat", "name", "given_name", "family_name", "email", "email_verified"],
  "code_challenge_methods_supported": ["S256"]
}
```

> **Lưu ý**: `issuer` trong discovery document là `https://localhost:5001` (từ `appsettings.json`). Khi chạy local qua HTTP port 5100, cần set `RequireHttpsMetadata = false` trong OIDC middleware và bỏ qua validate issuer URL nếu cần.

---

## Tóm Tắt Nhanh

```
1. Đăng ký client → nhận client_id (và client_secret nếu confidential)
2. Tạo PKCE: code_verifier (random) + code_challenge = SHA256(verifier)
3. Redirect user → GET /oauth2/authorize?client_id=...&code_challenge=...&scope=openid profile email
4. User đăng nhập → IdP redirect về redirect_uri?code=AUTH_CODE&state=...
5. Validate state → POST /oauth2/token với code + code_verifier
6. Nhận { access_token, id_token, refresh_token }
7. Xác minh id_token bằng JWKS
8. Gọi /oauth2/userinfo với access_token để lấy profile
9. Khi access_token hết hạn → dùng refresh_token để lấy token mới
10. Khi logout → revoke tokens + gọi /oauth2/logout
```

