# dev-browser — Các Lỗi Phổ Biến & Cách Tránh

## 1. Page Bị Stuck Sau Redirect Ra Ngoài

### Vấn đề
`dev-browser` dùng **persistent Chromium process** giữa các lần chạy. Khi page bị redirect đến URL không tồn tại (ví dụ `http://localhost:3000/callback` — redirect_uri của OIDC app), Chromium lưu trạng thái `chrome-error://chromewebdata/`. Lần chạy tiếp theo, `page.goto()` bị block vì page đang ở trạng thái lỗi.

### Triệu chứng
```
net::ERR_CONNECTION_REFUSED at http://localhost:5100/Login?...
```
Hoặc script timeout mà không có output.

### Cách Tránh

**Option 1: Kill Chromium trước mỗi test session**
```bash
pkill -f "chromium" 2>/dev/null; sleep 1
dev-browser --headless <<'EOF'
# ... script
EOF
```

**Option 2: Dùng `waitUntil: "commit"` thay vì `"domcontentloaded"` khi navigate có thể redirect ra ngoài**
```javascript
// ❌ SAI — block nếu redirect đến URL không tồn tại
await page.waitForNavigation({ timeout: 8000 });

// ✅ ĐÚNG — không block khi redirect ra ngoài
await Promise.all([
  page.waitForNavigation({ waitUntil: "commit", timeout: 8000 }).catch(() => {}),
  page.click('button[type="submit"]')
]);
await page.waitForTimeout(1000); // Chờ request được fire
```

**Option 3: Intercept request thay vì waitForNavigation**
```javascript
// Dùng khi redirect_uri không tồn tại (OIDC callback)
let callbackUrl = '';
page.on('request', req => {
  if (req.url().includes('localhost:3000')) callbackUrl = req.url();
});
await page.click('button[type="submit"]');
await page.waitForTimeout(2000);
// callbackUrl chứa URL đầy đủ kể cả ?code=...
```

---

## 2. Script Timeout 30s

### Vấn đề
`dev-browser` có timeout mặc định 30s cho mỗi script. Script quá dài (nhiều test, nhiều navigation) sẽ bị kill.

### Cách Tránh
- **Tách script thành nhiều lần chạy nhỏ** — mỗi lần test 1-2 scenarios
- Dùng `cat /tmp/script.js | dev-browser --headless` để script dễ đọc hơn
- Tránh dùng `await page.waitForTimeout()` quá nhiều

```bash
# ❌ SAI — 1 script dài làm nhiều thứ
dev-browser --headless <<'EOF'
// 10 tests, 5 navigations, 3 logins...
EOF

# ✅ ĐÚNG — tách ra
dev-browser --headless <<'EOF'
// Test 1-3: Login flow
EOF

dev-browser --headless <<'EOF'
// Test 4-6: Consent flow
EOF
```

---

## 3. SSO Session Còn Sót Giữa Các Test

### Vấn đề
`dev-browser` dùng persistent Chromium — cookies (bao gồm `oidc_session`) được giữ giữa các lần chạy. Test sau có thể bị ảnh hưởng bởi session từ test trước.

### Cách Tránh
```javascript
// Luôn logout trước khi test flow cần fresh session
const logoutBtn = page.locator('button', { hasText: /đăng xuất/i }).first();
if (await logoutBtn.count() > 0) {
  await Promise.all([page.waitForNavigation({ timeout: 5000 }), logoutBtn.click()]);
}

// Hoặc navigate về /Login để check
await page.goto(BASE + "/Login", { waitUntil: "domcontentloaded" });
// Nếu redirect về /Profile → có session → cần logout trước
```

---

## 4. DB Seed Không Chạy Vì Data Đã Tồn Tại

### Vấn đề
`DatabaseSeeder` chỉ insert nếu bảng trống (`if (!await context.Users.AnyAsync())`). Nếu DB đã có data cũ (từ lần chạy trước với config khác), seed mới không chạy → credentials sai.

### Cách Tránh
```bash
# Xóa data cũ trước khi seed
docker exec <postgres-container> psql -U <user> -d <db> -c "TRUNCATE users CASCADE; TRUNCATE clients CASCADE; TRUNCATE roles CASCADE; TRUNCATE audit_logs; TRUNCATE failed_login_attempts;"

# Sau đó seed lại
curl http://localhost:5100/dev/seed
```

---

## 5. Migration Chưa Apply Vào DB Đang Chạy

### Vấn đề
Khi thêm migration mới (ví dụ `AddRequireConsentToClients`), DB đang chạy chưa có cột mới. `dotnet ef database update` có thể báo "up to date" nếu migration file có timestamp không đúng thứ tự.

### Triệu chứng
```
Npgsql.PostgresException: 42703: column "require_consent" of relation "clients" does not exist
```

### Cách Tránh
```bash
# Kiểm tra migrations đã apply
docker exec <postgres> psql -U <user> -d <db> -c 'SELECT "MigrationId" FROM "__EFMigrationsHistory";'

# Nếu migration chưa có → apply thủ công
docker exec <postgres> psql -U <user> -d <db> -c "ALTER TABLE clients ADD COLUMN IF NOT EXISTS require_consent BOOLEAN NOT NULL DEFAULT TRUE;"

# Đăng ký vào EF history
docker exec <postgres> psql -U <user> -d <db> -c "INSERT INTO \"__EFMigrationsHistory\" VALUES ('20260415000000_AddRequireConsentToClients', '8.0.25');"
```

---

## 6. `waitForNavigation` Với Form Submit

### Vấn đề
Gọi `waitForNavigation` sau `click` có thể miss navigation nếu navigation xảy ra trước khi `waitForNavigation` được setup.

### Cách Tránh
```javascript
// ❌ SAI — có thể miss navigation
await page.click('button[type="submit"]');
await page.waitForNavigation({ timeout: 5000 });

// ✅ ĐÚNG — setup trước, click sau
await Promise.all([
  page.waitForNavigation({ timeout: 5000 }),
  page.click('button[type="submit"]')
]);
```

---

## 7. Antiforgery Token Trong Razor Pages

### Vấn đề
ASP.NET Core Razor Pages yêu cầu `__RequestVerificationToken` trong POST requests. `dev-browser` tự động xử lý vì nó dùng browser thật (cookies + form submission), nhưng cần đảm bảo form được submit đúng cách.

### Cách Tránh
- Luôn dùng `page.click('button[type="submit"]')` thay vì `page.evaluate(() => form.submit())`
- Không dùng `fetch()` hay `XMLHttpRequest` trong script để POST — dùng form submit thật

---

## 8. Named Page vs Anonymous Page

```javascript
// Named page — persistent, giữ cookies/session giữa các script
const page = await browser.getPage("main");

// Anonymous page — tự cleanup, KHÔNG giữ cookies
const page = await browser.newPage();
```

**Dùng named page** khi cần test SSO (cần giữ session cookie).
**Dùng anonymous page** khi cần fresh session không có cookies.

---

## Checklist Trước Khi Chạy UI Tests

- [ ] Server đang chạy (`curl http://localhost:5100/Login`)
- [ ] DB và Redis đang chạy (`docker ps`)
- [ ] Migration đã apply (`dotnet ef database update` hoặc check `__EFMigrationsHistory`)
- [ ] Seed data đã chạy (`curl http://localhost:5100/dev/seed`)
- [ ] Kill Chromium cũ nếu cần fresh state (`pkill -f chromium`)
- [ ] Script ngắn < 25s để tránh timeout
