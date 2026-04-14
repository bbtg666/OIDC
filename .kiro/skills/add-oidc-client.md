# Skill: Register and Use OIDC Client

Dùng khi: "đăng ký app mới với IdP", "tích hợp app X với auth", "thêm client mới"

## Đăng Ký Client Mới

### Qua API (Dynamic Registration)

```bash
# Confidential client (server-side app)
curl -X POST http://localhost:5100/oauth2/register \
  -H "Content-Type: application/json" \
  -d '{
    "clientName": "Tên App",
    "redirectUris": ["https://app.com/callback"],
    "clientType": "confidential",
    "allowedScopes": ["openid", "profile", "email", "offline_access"],
    "grantTypes": ["authorization_code", "refresh_token"]
  }'

# Public client (SPA/Mobile)
curl -X POST http://localhost:5100/oauth2/register \
  -H "Content-Type: application/json" \
  -d '{
    "clientName": "Tên SPA",
    "redirectUris": ["http://localhost:3000/callback"],
    "clientType": "public",
    "allowedScopes": ["openid", "profile", "email"]
  }'
```

Lưu `clientId` và `clientSecret` (chỉ trả về 1 lần).

### Qua Admin UI

1. Đăng nhập với tài khoản admin tại `/Login`
2. Vào `/Admin/Clients`
3. Click "Thêm client mới"

## Tích Hợp Vào App

### Bước 1: Tạo PKCE

```javascript
// JavaScript
const codeVerifier = generateCodeVerifier(); // 43-128 chars
const codeChallenge = await generateCodeChallenge(codeVerifier);
sessionStorage.setItem('code_verifier', codeVerifier);
```

### Bước 2: Redirect đến Authorization

```
GET http://localhost:5100/oauth2/authorize
  ?response_type=code
  &client_id=<CLIENT_ID>
  &redirect_uri=<REDIRECT_URI>
  &scope=openid profile email
  &state=<RANDOM_STATE>
  &code_challenge=<CODE_CHALLENGE>
  &code_challenge_method=S256
```

### Bước 3: Xử lý Callback

```javascript
const code = new URLSearchParams(window.location.search).get('code');
const state = new URLSearchParams(window.location.search).get('state');
// Validate state
```

### Bước 4: Đổi Code lấy Tokens

```javascript
const tokens = await fetch('http://localhost:5100/oauth2/token', {
  method: 'POST',
  headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
  body: new URLSearchParams({
    grant_type: 'authorization_code',
    code,
    code_verifier: sessionStorage.getItem('code_verifier'),
    redirect_uri: '<REDIRECT_URI>',
    client_id: '<CLIENT_ID>',
  }),
}).then(r => r.json());
```

### Bước 5: Gọi UserInfo

```javascript
const user = await fetch('http://localhost:5100/oauth2/userinfo', {
  headers: { Authorization: `Bearer ${tokens.access_token}` },
}).then(r => r.json());
```

## Scopes Có Sẵn

| Scope | Claims trả về |
|---|---|
| `openid` | `sub` |
| `profile` | `name`, `given_name`, `family_name`, `picture`, `updated_at` |
| `email` | `email`, `email_verified` |
| `offline_access` | Nhận thêm `refresh_token` |

## Discovery URL

```
http://localhost:5100/.well-known/openid-configuration
```

Hầu hết OIDC libraries tự đọc discovery document — chỉ cần cung cấp `authority = "http://localhost:5100"`.

## Checklist
- [ ] Client đã đăng ký và lưu clientId/clientSecret
- [ ] Redirect URI đã được whitelist
- [ ] PKCE được implement (bắt buộc)
- [ ] State parameter được validate (chống CSRF)
- [ ] Token được verify bằng JWKS trước khi dùng
