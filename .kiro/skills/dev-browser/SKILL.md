# dev-browser Skill

Skill này hướng dẫn cách dùng `dev-browser` để tự động hóa browser, test UI và test flow của ứng dụng web.

## Cài Đặt (Chỉ Cần 1 Lần)

```bash
# 1. Cài CLI
npm install -g dev-browser

# 2. Cài Playwright + Chromium
dev-browser install
```

Kiểm tra hoạt động:
```bash
dev-browser --headless <<'EOF'
const page = await browser.getPage("main");
await page.goto("https://example.com", { waitUntil: "domcontentloaded" });
console.log(await page.title());
EOF
```

---

## Cách Dùng Cơ Bản

### Chạy Script

```bash
# Inline (heredoc)
dev-browser --headless <<'EOF'
const page = await browser.getPage("main");
await page.goto("http://localhost:5100/Login");
console.log(await page.title());
EOF

# Từ file
cat /tmp/my_script.js | dev-browser --headless

# Connect đến Chrome đang chạy (không headless)
dev-browser --connect <<'EOF'
const tabs = await browser.listPages();
console.log(JSON.stringify(tabs));
EOF
```

### Script API

```javascript
// Lấy/tạo named page (persistent giữa các lần chạy)
const page = await browser.getPage("main");

// Tạo anonymous page (tự cleanup sau script)
const page = await browser.newPage();

// List tất cả tabs
const tabs = await browser.listPages();

// Đóng named page
await browser.closePage("main");
```

### Playwright API trên Page

```javascript
// Navigate
await page.goto(url, { waitUntil: "domcontentloaded" });

// Fill form
await page.fill('input[name="username"]', 'value');

// Click
await page.click('button[type="submit"]');

// Get text
const text = await page.textContent('body');
const title = await page.title();

// Locator
const btn = page.locator('button', { hasText: /text/i });
const count = await btn.count();

// Wait for navigation
await page.waitForNavigation({ timeout: 5000 });
await page.waitForURL('**/profile', { timeout: 5000 });

// Wait for timeout
await page.waitForTimeout(2000);

// Intercept requests
page.on('request', req => { if (req.url().includes('callback')) captured = req.url(); });

// Screenshot
const buf = await page.screenshot();
await saveScreenshot(buf, "screenshot.png");
```

---

## Pattern Chuẩn Cho Test

```javascript
const page = await browser.getPage("main");
const BASE = "http://localhost:5100";
let pass = 0, fail = 0;
function ok(label) { console.log(`  ✅ ${label}`); pass++; }
function ko(label, detail) { console.log(`  ❌ ${label}: ${detail}`); fail++; }

// ... tests ...

console.log(`\nResult: ${pass} passed, ${fail} failed`);
```

---

## Lưu Ý Quan Trọng

Xem file `PITFALLS.md` trong cùng thư mục này để tránh các lỗi phổ biến.
