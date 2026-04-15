# Test Flows — OIDC Identity Provider

Script mẫu để test các flow chính của app. Copy và chạy trực tiếp.

> **Trước khi chạy**: Đảm bảo server đang chạy tại `http://localhost:5100` và đã seed data.

---

## Setup

```bash
# Start server (nếu chưa chạy)
dotnet run --project src/OidcIdp.Api --urls "http://localhost:5100"

# Seed data
curl http://localhost:5100/dev/seed

# Credentials mặc định (từ appsettings.Development.json)
# Username: dev-admin / Password: Dev-Seed-Pass1!
# Username: dev-user  / Password: Dev-Seed-Pass1!
# First-party client:  confidential-client  (RequireConsent=false)
# Third-party client:  public-spa-client    (RequireConsent=true)
```

---

## Flow 1: Direct Login + Profile + Logout

```bash
pkill -f chromium 2>/dev/null; sleep 1
dev-browser --headless <<'EOF'
const page = await browser.getPage("main");
const BASE = "http://localhost:5100";
let pass = 0, fail = 0;
function ok(l) { console.log(`  ✅ ${l}`); pass++; }
function ko(l, d) { console.log(`  ❌ ${l}: ${d}`); fail++; }

// Login page loads
await page.goto(`${BASE}/Login`, { waitUntil: "domcontentloaded" });
(await page.title()).includes("Đăng nhập") ? ok("Login page") : ko("Login page", await page.title());

// Wrong password
await page.fill('input[name="username"]', 'dev-admin');
await page.fill('input[name="password"]', 'wrongpass');
await Promise.all([page.waitForNavigation({ timeout: 5000 }), page.click('button[type="submit"]')]);
(await page.locator('.text-red-300').count() > 0) ? ok("Wrong password error") : ko("Wrong password", "no error");

// Correct login
await page.fill('input[name="username"]', 'dev-admin');
await page.fill('input[name="password"]', 'Dev-Seed-Pass1!');
await Promise.all([page.waitForNavigation({ timeout: 6000 }), page.click('button[type="submit"]')]);
page.url().includes('/Profile') ? ok("Login → /Profile") : ko("Login redirect", page.url());

// Profile content
const body = await page.textContent('body');
(body.includes('dev-admin') || body.includes('Dev')) ? ok("Profile shows user info") : ko("Profile content", "no user info");

// SSO: revisit Login → auto redirect
await page.goto(`${BASE}/Login`, { waitUntil: "domcontentloaded" });
page.url().includes('/Profile') ? ok("SSO: no re-login") : ko("SSO", page.url());

// Logout
const logoutBtn = page.locator('button', { hasText: /đăng xuất/i }).first();
await Promise.all([page.waitForNavigation({ timeout: 5000 }), logoutBtn.click()]);
page.url().includes('/Login') ? ok("Logout → /Login") : ko("Logout", page.url());

console.log(`\nResult: ${pass} passed, ${fail} failed`);
EOF
```

---

## Flow 2: OIDC Third-Party → Consent Screen → Deny

```bash
pkill -f chromium 2>/dev/null; sleep 1
dev-browser --headless <<'EOF'
const page = await browser.getPage("main");
const BASE = "http://localhost:5100";
const OIDC = `${BASE}/Login?client_id=public-spa-client&redirect_uri=http://localhost:3000/callback&scope=openid+profile+email&state=test-state&response_type=code&code_challenge=abc123&code_challenge_method=S256`;

await page.goto(OIDC, { waitUntil: "domcontentloaded" });
await page.fill('input[name="username"]', 'dev-admin');
await page.fill('input[name="password"]', 'Dev-Seed-Pass1!');
await Promise.all([page.waitForNavigation({ timeout: 6000 }), page.click('button[type="submit"]')]);

if (page.url().includes('/Consent')) {
  console.log("✅ Third-party OIDC → Consent Screen");
  
  const body = await page.textContent('body');
  body.includes('Dev Public SPA Client') ? console.log("✅ App name shown") : console.log("❌ App name missing");
  (body.includes('profile') || body.includes('email')) ? console.log("✅ Scopes shown") : console.log("❌ Scopes missing");
  
  // Deny
  let denyUrl = '';
  page.on('request', req => { if (req.url().includes('localhost:3000')) denyUrl = req.url(); });
  await page.locator('button', { hasText: /từ chối/i }).click();
  await page.waitForTimeout(2000);
  
  denyUrl.includes('error=access_denied') ? console.log("✅ Deny → access_denied") : console.log("❌ Deny URL:", denyUrl);
  denyUrl.includes('state=test-state') ? console.log("✅ State preserved") : console.log("❌ State missing");
} else {
  console.log("❌ Expected /Consent, got:", page.url());
}
EOF
```

---

## Flow 3: OIDC Third-Party → Consent Screen → Allow → Get Code

```bash
pkill -f chromium 2>/dev/null; sleep 1
dev-browser --headless <<'EOF'
const page = await browser.getPage("main");
const BASE = "http://localhost:5100";
const OIDC = `${BASE}/Login?client_id=public-spa-client&redirect_uri=http://localhost:3000/callback&scope=openid+profile+email&state=allow-state&response_type=code&code_challenge=abc123&code_challenge_method=S256`;

await page.goto(OIDC, { waitUntil: "domcontentloaded" });
await page.fill('input[name="username"]', 'dev-user');
await page.fill('input[name="password"]', 'Dev-Seed-Pass1!');
await Promise.all([page.waitForNavigation({ timeout: 6000 }), page.click('button[type="submit"]')]);

if (page.url().includes('/Consent')) {
  let allowUrl = '';
  page.on('request', req => { if (req.url().includes('localhost:3000')) allowUrl = req.url(); });
  
  await Promise.all([
    page.waitForNavigation({ waitUntil: "commit", timeout: 8000 }).catch(() => {}),
    page.locator('button', { hasText: /cho phép/i }).click()
  ]);
  await page.waitForTimeout(1000);
  
  allowUrl.includes('code=') ? console.log("✅ Allow → code issued:", allowUrl.substring(0, 70)) : console.log("❌ No code:", allowUrl);
  allowUrl.includes('state=allow-state') ? console.log("✅ State preserved") : console.log("❌ State missing");
} else {
  console.log("❌ Expected /Consent, got:", page.url());
}
EOF
```

---

## Flow 4: Consent Persistence (Second Login Skips Consent)

> Chạy sau Flow 3 (dev-user đã consent)

```bash
# Không cần pkill — dùng session mới (dev-user đã consent từ Flow 3)
dev-browser --headless <<'EOF'
const page = await browser.getPage("main");
const BASE = "http://localhost:5100";

// Logout dev-user nếu đang login
await page.goto(BASE + "/Profile", { waitUntil: "domcontentloaded" }).catch(() => {});
const logoutBtn = page.locator('button', { hasText: /đăng xuất/i }).first();
if (await logoutBtn.count() > 0) {
  await Promise.all([page.waitForNavigation({ timeout: 5000 }), logoutBtn.click()]);
}

const OIDC = `${BASE}/Login?client_id=public-spa-client&redirect_uri=http://localhost:3000/callback&scope=openid+profile+email&state=s3&response_type=code&code_challenge=abc123&code_challenge_method=S256`;
await page.goto(OIDC, { waitUntil: "domcontentloaded" });
await page.fill('input[name="username"]', 'dev-user');
await page.fill('input[name="password"]', 'Dev-Seed-Pass1!');

let codeUrl = '';
page.on('request', req => { if (req.url().includes('localhost:3000')) codeUrl = req.url(); });
await Promise.all([
  page.waitForNavigation({ waitUntil: "commit", timeout: 8000 }).catch(() => {}),
  page.click('button[type="submit"]')
]);
await page.waitForTimeout(1000);

if (!page.url().includes('/Consent') && codeUrl.includes('code=')) {
  console.log("✅ Consent persistence: second login skips consent, code issued directly");
} else if (page.url().includes('/Consent')) {
  console.log("❌ Consent shown again (should be skipped)");
}
EOF
```

---

## Flow 5: First-Party Client Skips Consent

```bash
pkill -f chromium 2>/dev/null; sleep 1
dev-browser --headless <<'EOF'
const page = await browser.getPage("main");
const BASE = "http://localhost:5100";
const OIDC_FIRST = `${BASE}/Login?client_id=confidential-client&redirect_uri=https://app.example.com/callback&scope=openid+profile+email&state=s4&response_type=code&code_challenge=abc123&code_challenge_method=S256`;

await page.goto(OIDC_FIRST, { waitUntil: "domcontentloaded" });
await page.fill('input[name="username"]', 'dev-admin');
await page.fill('input[name="password"]', 'Dev-Seed-Pass1!');

let firstPartyUrl = '';
page.on('request', req => { if (req.url().includes('app.example.com')) firstPartyUrl = req.url(); });
await Promise.all([
  page.waitForNavigation({ waitUntil: "commit", timeout: 8000 }).catch(() => {}),
  page.click('button[type="submit"]')
]);
await page.waitForTimeout(1000);

if (!page.url().includes('/Consent') && firstPartyUrl.includes('code=')) {
  console.log("✅ First-party: skips consent, code issued:", firstPartyUrl.substring(0, 70));
} else if (page.url().includes('/Consent')) {
  console.log("❌ First-party showed consent (should skip)");
}
EOF
```

---

## Flow 6: Admin UI

```bash
# Cần đang login là admin (chạy sau Flow 1 hoặc login lại)
dev-browser --headless <<'EOF'
const page = await browser.getPage("main");
const BASE = "http://localhost:5100";

// Login nếu chưa
if (!page.url().includes(BASE)) {
  await page.goto(BASE + "/Login", { waitUntil: "domcontentloaded" });
  await page.fill('input[name="username"]', 'dev-admin');
  await page.fill('input[name="password"]', 'Dev-Seed-Pass1!');
  await Promise.all([page.waitForNavigation({ timeout: 6000 }), page.click('button[type="submit"]')]);
}

// Admin Users
await page.goto(BASE + "/Admin/Users", { waitUntil: "domcontentloaded" });
page.url().includes('/Admin/Users') ? console.log("✅ Admin Users accessible") : console.log("❌", page.url());

// Admin Clients
await page.goto(BASE + "/Admin/Clients", { waitUntil: "domcontentloaded" });
const body = await page.textContent('body');
page.url().includes('/Admin/Clients') ? console.log("✅ Admin Clients accessible") : console.log("❌", page.url());
body.includes('First-party') ? console.log("✅ First-party badge shown") : console.log("❌ No First-party badge");
body.includes('Third-party') ? console.log("✅ Third-party badge shown") : console.log("❌ No Third-party badge");
body.includes('confidential-client') ? console.log("✅ Client list loaded") : console.log("❌ No clients");
EOF
```

---

## Flow 7: Register + Login

```bash
pkill -f chromium 2>/dev/null; sleep 1
dev-browser --headless <<'EOF'
const page = await browser.getPage("main");
const BASE = "http://localhost:5100";
const TS = Date.now();

// Register
await page.goto(`${BASE}/Register`, { waitUntil: "domcontentloaded" });
await page.fill('input[name="Username"]', `testuser${TS}`);
await page.fill('input[name="Email"]', `test${TS}@localhost`);
await page.fill('input[name="Password"]', 'TestPass123!');
await page.fill('input[name="ConfirmPassword"]', 'TestPass123!');
await page.fill('input[name="GivenName"]', 'Test');
await page.fill('input[name="FamilyName"]', 'User');
await Promise.all([page.waitForNavigation({ timeout: 6000 }), page.click('button[type="submit"]')]);

page.url().includes('/Login') ? console.log("✅ Register → /Login") : console.log("❌ Register redirect:", page.url());
const body = await page.textContent('body');
body.includes('thành công') || body.includes('registered') ? console.log("✅ Success message shown") : console.log("❌ No success message");

// Login with new account
await page.fill('input[name="username"]', `testuser${TS}`);
await page.fill('input[name="password"]', 'TestPass123!');
await Promise.all([page.waitForNavigation({ timeout: 6000 }), page.click('button[type="submit"]')]);
page.url().includes('/Profile') ? console.log("✅ New user login → /Profile") : console.log("❌", page.url());
EOF
```

---

## Chạy Tất Cả Flows

```bash
#!/bin/bash
echo "=== UI Test Suite ==="
echo ""

echo "--- Flow 1: Direct Login ---"
pkill -f chromium 2>/dev/null; sleep 1
# ... (paste Flow 1 script)

echo "--- Flow 2: Consent Deny ---"
pkill -f chromium 2>/dev/null; sleep 1
# ... (paste Flow 2 script)

# etc.
```
