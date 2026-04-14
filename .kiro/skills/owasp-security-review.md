# OWASP Security Review Skill

## Mục Đích

Rà soát toàn bộ codebase theo tiêu chuẩn OWASP Top 10 để phát hiện và fix các lỗ hổng bảo mật.

---

## Khi Nào Dùng Skill Này

- Trước khi deploy lên production
- Sau khi thêm tính năng mới liên quan đến authentication/authorization
- Khi có yêu cầu security audit
- Định kỳ (mỗi sprint hoặc mỗi release)

---

## OWASP Top 10 Checklist cho Project Này

### A01 — Broken Access Control

**Kiểm tra:**
- [ ] Tất cả admin pages (`/Admin/*`) đều có `GetAdminUserIdAsync()` guard
- [ ] Session cookie là `HttpOnly`, `Secure`, `SameSite=Lax`
- [ ] Không có endpoint nào trả về data của user khác khi chỉ biết ID
- [ ] `redirect_uri` luôn được validate theo whitelist đã đăng ký
- [ ] Authorization Code chỉ dùng được 1 lần (one-time use)

**Cách kiểm tra trong code:**
```bash
# Tìm tất cả Razor Pages không có session check
grep -r "OnGetAsync\|OnPostAsync" src/OidcIdp.Api/Pages/ --include="*.cs" -l
# Verify mỗi file đều có: Request.Cookies["oidc_session"] check
```

---

### A02 — Cryptographic Failures

**Kiểm tra:**
- [ ] Passwords hash bằng BCrypt (không dùng MD5/SHA1)
- [ ] JWT ký bằng RS256 (asymmetric), không dùng HS256 với shared secret
- [ ] RSA key >= 2048 bits
- [ ] Reset token hash bằng SHA256 trước khi lưu DB
- [ ] HTTPS bắt buộc (HSTS enabled)
- [ ] TLS 1.2+ (không cho phép TLS 1.0/1.1)
- [ ] Không lưu plain-text password ở bất kỳ đâu

**Cách kiểm tra:**
```bash
# Tìm BCrypt usage
grep -r "BCrypt\|HashPassword" src/ --include="*.cs"
# Tìm RS256
grep -r "RS256\|RsaSha256" src/ --include="*.cs"
# Kiểm tra không có plain password
grep -r "password\s*=" src/ --include="*.cs" -i | grep -v "Hash\|BCrypt\|test\|mock"
```

---

### A03 — Injection

**SQL Injection:**
- [ ] Tất cả DB queries dùng EF Core với parameterized queries (LINQ)
- [ ] Không có raw SQL string concatenation
- [ ] Không dùng `FromSqlRaw()` với user input chưa sanitize

**Cách kiểm tra:**
```bash
# Tìm raw SQL
grep -r "FromSqlRaw\|ExecuteSqlRaw\|FromSql" src/ --include="*.cs"
# Nếu có, verify không có string interpolation với user input
```

**XSS (Cross-Site Scripting):**
- [ ] Razor Pages tự động HTML-encode output (`@variable`)
- [ ] Không dùng `@Html.Raw()` với user input
- [ ] Content-Security-Policy header được set

**Cách kiểm tra:**
```bash
grep -r "Html.Raw\|HtmlString" src/OidcIdp.Api/Pages/ --include="*.cshtml"
```

---

### A04 — Insecure Design

**Kiểm tra:**
- [ ] PKCE bắt buộc cho tất cả Authorization Code flows
- [ ] `state` parameter validate để chống CSRF
- [ ] `nonce` trong ID Token để chống replay attack
- [ ] Authorization Code TTL <= 10 phút
- [ ] Refresh Token rotation (old token bị revoke sau khi dùng)

---

### A05 — Security Misconfiguration

**Kiểm tra:**
- [ ] Không có stack trace trong error responses (production)
- [ ] Global exception handler trả về generic error message
- [ ] Dev endpoints (`/dev/seed`) chỉ available trong Development environment
- [ ] CORS không được set quá rộng (nếu có)
- [ ] Không có default credentials trong production config

**Cách kiểm tra:**
```bash
# Verify dev-only endpoints
grep -r "IsDevelopment\|MapGet.*dev" src/OidcIdp.Api/Program.cs
# Verify no stack trace in responses
grep -r "Exception\|StackTrace" src/OidcIdp.Api/ --include="*.cs" | grep -v "catch\|//\|test"
```

---

### A06 — Vulnerable and Outdated Components

**Kiểm tra:**
```bash
# Check for known vulnerabilities
dotnet list package --vulnerable
dotnet list package --outdated
```

---

### A07 — Identification and Authentication Failures

**Kiểm tra:**
- [ ] Account lockout sau 5 lần sai trong 10 phút (15 phút lockout)
- [ ] Password minimum 8 ký tự
- [ ] Session invalidation khi logout (global logout)
- [ ] Session TTL 8 giờ
- [ ] Không expose userId trong URL params
- [ ] Rate limiting trên login endpoint

**Cách kiểm tra:**
```bash
grep -r "MaxFailedAttempts\|LockoutDuration" src/ --include="*.cs"
grep -r "InvalidateAllUserSessions" src/ --include="*.cs"
```

---

### A08 — Software and Data Integrity Failures

**Kiểm tra:**
- [ ] JWT signature được verify trước khi trust claims
- [ ] JWKS endpoint public key được cache hợp lý
- [ ] Không trust user-supplied `client_id` mà không verify trong DB

---

### A09 — Security Logging and Monitoring Failures

**Kiểm tra:**
- [ ] Login success/failure được log vào audit_logs
- [ ] Token issuance/revocation được log
- [ ] Logout được log
- [ ] Không log sensitive data (passwords, tokens) trong audit logs
- [ ] IP address được ghi trong audit logs

**Cách kiểm tra:**
```bash
grep -r "AuditLogger\|LogAsync" src/ --include="*.cs" | grep -v "test\|mock"
```

---

### A10 — Server-Side Request Forgery (SSRF)

**Kiểm tra:**
- [ ] `redirect_uri` chỉ redirect về URLs đã đăng ký (whitelist)
- [ ] Không có endpoint nào fetch URL từ user input
- [ ] `picture_url` trong profile không được server-side fetch

---

## Workflow Thực Hiện Review

### Bước 1: Automated Scan
```bash
# Check vulnerable packages
dotnet list package --vulnerable

# Build để phát hiện compile warnings liên quan security
dotnet build OidcIdp.sln -warnaserror

# Run all tests
dotnet test tests/OidcIdp.UnitTests
```

### Bước 2: Manual Code Review
Đọc từng file theo thứ tự ưu tiên:
1. `src/OidcIdp.Api/Controllers/` — API endpoints (attack surface)
2. `src/OidcIdp.Api/Pages/` — Razor Pages (user-facing)
3. `src/OidcIdp.Infrastructure/Services/` — Business logic
4. `src/OidcIdp.Api/Program.cs` — Middleware pipeline

### Bước 3: Report
Tạo report với format:
```
## Security Finding: [OWASP Category]
**Severity**: Critical / High / Medium / Low
**Location**: file:line
**Description**: Mô tả lỗ hổng
**Impact**: Tác động nếu bị khai thác
**Fix**: Cách fix
**Status**: Open / Fixed
```

### Bước 4: Fix và Verify
- Fix từng finding theo severity (Critical → High → Medium → Low)
- Viết test case để verify fix
- Re-run checklist sau khi fix

---

## Severity Definitions

| Severity | Mô tả | Ví dụ |
|---|---|---|
| Critical | Có thể compromise toàn bộ hệ thống | SQL injection, auth bypass |
| High | Ảnh hưởng nghiêm trọng đến security | XSS stored, IDOR |
| Medium | Có thể bị khai thác trong điều kiện nhất định | CSRF, open redirect |
| Low | Ít nguy hiểm, best practice | Missing security headers |
