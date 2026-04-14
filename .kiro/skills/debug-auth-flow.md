# Skill: Debug Authentication Flow

Dùng khi: "lỗi đăng nhập", "token không hợp lệ", "redirect sai", "server_error khi login"

## Checklist Debug Theo Lỗi

### `{"error":"server_error"}`
1. Xem log API ngay lập tức:
   ```bash
   # Nếu chạy background process, đọc output
   # Nếu chạy terminal, xem stderr
   ```
2. Kiểm tra PostgreSQL đang chạy: `docker ps | grep postgres`
3. Kiểm tra Redis đang chạy: `docker ps | grep redis`
4. Kiểm tra connection string trong `appsettings.json`
5. Kiểm tra migration đã apply: `dotnet ef database update`
6. Kiểm tra seed data: `curl http://localhost:5100/dev/seed`

### `{"error":"invalid_client"}`
- Client chưa được đăng ký hoặc `client_id` sai
- Chạy seed: `curl http://localhost:5100/dev/seed`
- Hoặc đăng ký client mới qua `POST /oauth2/register`

### `{"error":"invalid_grant"}`
- Authorization code đã hết hạn (TTL 10 phút)
- Code đã được dùng rồi (one-time use)
- `redirect_uri` trong token request không khớp authorization request
- `code_verifier` không khớp `code_challenge` (PKCE fail)

### `{"error":"invalid_token"}` tại UserInfo
- Access token hết hạn (TTL 3600s)
- Token đã bị revoke
- Token không được ký bởi IdP này

### Trang Login hiển thị ký tự lạ
- File `.cshtml` dùng `{{!-- --}}` thay vì `@* *@`
- Sửa tất cả comments trong file `.cshtml` sang Razor syntax

### Redirect về app nhưng không có `code`
- Kiểm tra `redirect_uri` có trong whitelist của client
- Kiểm tra `response_type=code` trong authorization request

### Session cookie không được set
- Kiểm tra `Secure = Request.IsHttps` — nếu chạy HTTP thì set `Secure = false`
- Kiểm tra `SameSite` policy

## Kiểm Tra Nhanh

```bash
BASE=http://localhost:5100

# 1. API đang chạy?
curl -s -o /dev/null -w "%{http_code}" $BASE/.well-known/openid-configuration
# Mong đợi: 200

# 2. DB có data?
curl -s $BASE/dev/seed
# Mong đợi: {"message":"Seed data applied successfully."}

# 3. Login hoạt động?
curl -X POST $BASE/oauth2/authorize/login \
  -H "Content-Type: application/x-www-form-urlencoded" \
  -d "username=alice&password=Password123!&client_id=public-spa-client&redirect_uri=http://localhost:3000/callback&scope=openid&state=test" \
  -v 2>&1 | grep -E "HTTP|Location"
# Mong đợi: HTTP 302, Location: http://localhost:3000/callback?code=...

# 4. JWKS hoạt động?
curl -s $BASE/.well-known/jwks.json | python3 -m json.tool
# Mong đợi: JSON với keys array
```

## Restart API Sạch

```bash
# Kill tất cả process cũ
pkill -9 -f "dotnet.*OidcIdp" 2>/dev/null
pkill -9 -f "OidcIdp.Api" 2>/dev/null
sleep 2

# Start lại
dotnet run --project src/OidcIdp.Api --urls "http://localhost:5100"
```

## Checklist
- [ ] API đang chạy đúng port
- [ ] PostgreSQL healthy
- [ ] Redis healthy
- [ ] Seed data đã được apply
- [ ] Log API không có exception
