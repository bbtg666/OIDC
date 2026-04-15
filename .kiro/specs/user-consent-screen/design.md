# Tài Liệu Thiết Kế Kỹ Thuật: User Consent Screen

## Tổng Quan

Feature này bổ sung luồng **User Consent Screen** vào OIDC Identity Provider hiện có. Khi một Third_Party_Client (có `require_consent = true`) khởi tạo OIDC flow, sau khi End_User xác thực thành công, hệ thống sẽ kiểm tra consent và redirect đến `/Consent` nếu cần. End_User có thể đồng ý hoặc từ chối; quyết định được lưu vào bảng `consents` đã có sẵn.

### Những Gì Đã Có Sẵn (Không Thay Đổi)

- Bảng `consents`: `(id, user_id, client_id, scopes[], granted_at)` — dùng nguyên
- `IConsentService` interface: `CheckConsentAsync`, `SaveConsentAsync` — dùng nguyên
- `ConsentService` implementation — dùng nguyên, không sửa
- `ConsentCheckResult` record: `(bool RequiresConsent, string[] ScopesRequiringConsent)` — dùng nguyên
- `Login.cshtml.cs` — sẽ được sửa để tích hợp consent check

### Những Gì Cần Thêm

1. Migration: thêm cột `require_consent` vào bảng `clients`
2. Cập nhật `ClientEntity` với property `RequireConsent`
3. Cập nhật `OidcClient` domain model với field `RequireConsent`
4. Razor Page `/Consent` (`Consent.cshtml` + `Consent.cshtml.cs`)
5. Sửa `Login.cshtml.cs`: sau khi xác thực thành công → kiểm tra `require_consent` + `ConsentService`
6. Sửa `Admin/Clients.cshtml` + `Clients.cshtml.cs`: thêm toggle `require_consent`
7. Unit tests + property tests cho consent logic

---

## Luồng Xử Lý (Flow)

### Luồng Tổng Thể

```
End_User xác thực thành công tại /Login (OIDC flow)
    │
    ▼
Lấy client từ ClientRegistry
    │
    ├─ client.RequireConsent = false ──────────────────────────────────────────►
    │                                                                           │
    ├─ client.RequireConsent = true                                             │
    │       │                                                                   │
    │       ▼                                                                   │
    │  ConsentService.CheckConsentAsync(userId, clientId, scopes)               │
    │       │                                                                   │
    │       ├─ RequiresConsent = false (đã đồng ý đủ) ──────────────────────────┤
    │       │                                                                   │
    │       └─ RequiresConsent = true (cần consent)                             │
    │               │                                                           │
    │               ▼                                                           │
    │       Lưu OIDC context vào session                                        │
    │       Redirect → /Consent                                                 │
    │               │                                                           │
    │       ┌───────┴────────┐                                                  │
    │       │                │                                                  │
    │    [Đồng ý]         [Từ chối]                                             │
    │       │                │                                                  │
    │       ▼                ▼                                                  │
    │  SaveConsent     Redirect →                                               │
    │       │          redirect_uri                                             │
    │       │          ?error=access_denied                                     │
    │       ▼                                                                   │
    │  IssueAuthCode                                                            │
    │       │                                                                   ▼
    └───────┴──────────────────────────────────────────────────────────►
                                                                    Redirect →
                                                                    redirect_uri
                                                                    ?code=...&state=...
```

### Sequence Diagram

```
End_User → /Login (POST credentials)
    Login.cshtml.cs → CredentialValidator.ValidateAsync()
    Login.cshtml.cs → ClientRegistry.GetClientAsync(clientId)
    
    if client.RequireConsent == true:
        Login.cshtml.cs → ConsentService.CheckConsentAsync(userId, clientId, scopes)
        
        if RequiresConsent == true:
            Login.cshtml.cs → Session: lưu ConsentContext
            Login.cshtml.cs → Redirect /Consent
            
            End_User → /Consent (GET)
            Consent.cshtml.cs → Session: đọc ConsentContext
            Consent.cshtml.cs → ClientRegistry.GetClientAsync(clientId)
            Consent.cshtml.cs → Render page (tên app, scopes cần consent)
            
            End_User → /Consent (POST allow)
            Consent.cshtml.cs → ConsentService.SaveConsentAsync(userId, clientId, scopes)
            Consent.cshtml.cs → AuthorizationService.IssueAuthorizationCodeAsync(userId, authRequest)
            Consent.cshtml.cs → AuditLogger.LogAsync("consent_granted")
            Consent.cshtml.cs → Redirect redirect_uri?code=...&state=...
            
            End_User → /Consent (POST deny)
            Consent.cshtml.cs → AuditLogger.LogAsync("consent_denied")
            Consent.cshtml.cs → Redirect redirect_uri?error=access_denied&state=...
        
        else (RequiresConsent == false):
            Login.cshtml.cs → AuthorizationService.IssueAuthorizationCodeAsync(userId, authRequest)
            Login.cshtml.cs → Redirect redirect_uri?code=...&state=...
    
    else (RequireConsent == false):
        Login.cshtml.cs → AuthorizationService.IssueAuthorizationCodeAsync(userId, authRequest)
        Login.cshtml.cs → Redirect redirect_uri?code=...&state=...
```

---

## Thay Đổi Data Model

### 1. Migration: Thêm Cột `require_consent`

```sql
ALTER TABLE clients
ADD COLUMN require_consent BOOLEAN NOT NULL DEFAULT TRUE;

-- First-party clients (nếu có seed data) cần update thủ công:
-- UPDATE clients SET require_consent = FALSE WHERE client_id = 'first-party-client-id';
```

### 2. Cập Nhật `ClientEntity`

```csharp
// src/OidcIdp.Infrastructure/Data/Entities/ClientEntity.cs
[Column("require_consent")]
public bool RequireConsent { get; set; } = true;
```

### 3. Cập Nhật `OidcClient` Domain Model

```csharp
// src/OidcIdp.Domain/Models/OidcClient.cs
public record OidcClient(
    string ClientId,
    string ClientName,
    string ClientType,
    string[] RedirectUris,
    string[] AllowedScopes,
    string[] GrantTypes,
    bool RequireConsent = true   // thêm field mới, default true
);
```

### 4. Model `ConsentContext` (mới)

Lưu OIDC context vào session khi redirect sang `/Consent`:

```csharp
// src/OidcIdp.Domain/Models/ConsentContext.cs
public record ConsentContext(
    string UserId,
    string ClientId,
    string RedirectUri,
    string Scope,
    string? State,
    string? Nonce,
    string? CodeChallenge,
    string? CodeChallengeMethod
);
```

Session key: `consent_context` (JSON serialized, lưu trong session cookie hoặc server-side session).

---

## Thành Phần Mới

### 1. `Consent.cshtml` + `Consent.cshtml.cs`

**Vị trí:** `src/OidcIdp.Api/Pages/Auth/Consent.cshtml`

**GET handler:**
1. Kiểm tra session cookie `oidc_session` → nếu không có, redirect `/Login`
2. Đọc `ConsentContext` từ `HttpContext.Session` (key: `"consent_context"`)
3. Nếu không có context → redirect `/Login`
4. Gọi `ClientRegistry.GetClientAsync(clientId)` để lấy tên app
5. Gọi `ConsentService.CheckConsentAsync(userId, clientId, scopes)` để lấy `ScopesRequiringConsent`
6. Nếu `RequiresConsent = false` (race condition: đã đồng ý rồi) → issue code và redirect
7. Render page với: tên app, danh sách scopes cần consent + descriptions

**POST Allow handler:**
1. Kiểm tra session + context (giống GET)
2. Gọi `ConsentService.SaveConsentAsync(userId, clientId, allGrantedScopes)`
3. Gọi `AuthorizationService.IssueAuthorizationCodeAsync(userId, authRequest)`
4. Gọi `AuditLogger.LogAsync("consent_granted", ...)`
5. Xóa `ConsentContext` khỏi session
6. Redirect `redirect_uri?code=...&state=...`

**POST Deny handler:**
1. Kiểm tra session + context (giống GET)
2. Gọi `AuditLogger.LogAsync("consent_denied", ...)`
3. Xóa `ConsentContext` khỏi session
4. Redirect `redirect_uri?error=access_denied&error_description=User+denied+access[&state=...]`

**Scope Descriptions (static mapping):**

```csharp
private static readonly Dictionary<string, string> ScopeDescriptions = new()
{
    ["openid"]         = "Xác minh danh tính của bạn",
    ["profile"]        = "Xem thông tin cá nhân (tên, ảnh đại diện)",
    ["email"]          = "Xem địa chỉ email của bạn",
    ["offline_access"] = "Duy trì quyền truy cập khi bạn không online",
};
```

### 2. Sửa `Login.cshtml.cs`

Thêm logic sau khi xác thực thành công trong OIDC flow:

```csharp
// Sau khi tạo session thành công, trong OIDC flow:
if (IsOidcFlow)
{
    var client = await _clientRegistry.GetClientAsync(ClientId, ct);
    
    if (client?.RequireConsent == true)
    {
        var scopes = Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var consentResult = await _consentService.CheckConsentAsync(userId, ClientId, scopes, ct);
        
        if (consentResult.RequiresConsent)
        {
            // Lưu context vào session, redirect sang /Consent
            var context = new ConsentContext(userId, ClientId, RedirectUri, Scope, State, Nonce, CodeChallenge, CodeChallengeMethod);
            HttpContext.Session.SetString("consent_context", JsonSerializer.Serialize(context));
            return Redirect("/Consent");
        }
    }
    
    // First-party hoặc đã có consent đủ → issue code ngay
    var authRequest = BuildAuthRequest();
    var authCode = await _authorizationService.IssueAuthorizationCodeAsync(userId, authRequest, ct);
    return Redirect(BuildCallbackUrl(authCode));
}
```

**Lưu ý:** Cần thêm `services.AddSession()` và `app.UseSession()` vào `Program.cs` nếu chưa có, hoặc dùng `TempData` thay thế.

### 3. Sửa `Admin/Clients.cshtml` + `Clients.cshtml.cs`

- Thêm cột "Consent" vào bảng danh sách clients
- Thêm toggle `require_consent` (checkbox hoặc toggle switch)
- Thêm POST handler `OnPostToggleRequireConsentAsync(Guid clientDbId, bool requireConsent)`

---

## Cập Nhật `ClientRegistry`

`ClientRegistry.GetClientAsync` cần map thêm field `RequireConsent` từ `ClientEntity` sang `OidcClient`:

```csharp
// src/OidcIdp.Infrastructure/Services/ClientRegistry.cs
private static OidcClient MapToOidcClient(ClientEntity entity) => new(
    ClientId: entity.ClientId,
    ClientName: entity.ClientName,
    ClientType: entity.ClientType,
    RedirectUris: entity.RedirectUris,
    AllowedScopes: entity.AllowedScopes,
    GrantTypes: entity.GrantTypes,
    RequireConsent: entity.RequireConsent   // thêm
);
```

---

## Cập Nhật `DatabaseSeeder`

Seed data cần phân biệt first-party và third-party:

```csharp
// First-party client (ví dụ: internal dashboard)
new ClientEntity { ..., RequireConsent = false }

// Third-party client (ví dụ: external app)
new ClientEntity { ..., RequireConsent = true }
```

---

## Thuộc Tính Đúng Đắn (Correctness Properties)

### Property CS-1: Consent Screen Bắt Buộc Với Third-Party Client

*Với bất kỳ* cặp (user, client) nào có `client.RequireConsent = true` và `ConsentService.CheckConsentAsync` trả về `RequiresConsent = true`, Login_Flow phải redirect đến `/Consent` — không được cấp phát Authorization Code trực tiếp.

**Validates: Requirements 2.1, 2.2**

---

### Property CS-2: Bỏ Qua Consent Với First-Party Client

*Với bất kỳ* client nào có `require_consent = false`, Login_Flow phải cấp phát Authorization Code ngay sau khi xác thực thành công — không redirect đến `/Consent` trong bất kỳ trường hợp nào.

**Validates: Requirements 2.3**

---

### Property CS-3: Bỏ Qua Consent Khi Đã Đồng Ý Đủ Scopes

*Với bất kỳ* cặp (user, client) nào đã có consent record đầy đủ cho tập scopes S, khi Login_Flow kiểm tra với scopes ⊆ S, `ConsentService.CheckConsentAsync` phải trả về `RequiresConsent = false` và Login_Flow phải cấp phát Authorization Code ngay.

**Validates: Requirements 2.4, 6.4**

---

### Property CS-4: Từ Chối Consent → Không Cấp Code

*Với bất kỳ* OIDC context hợp lệ nào, khi End_User nhấn "Từ chối", Authorization_Server phải không cấp phát Authorization Code và redirect về `redirect_uri` với `error=access_denied`.

**Validates: Requirements 5.1, 5.2, 5.3**

---

### Property CS-5: Đồng Ý Consent → Lưu Vào DB, Cấp Code

*Với bất kỳ* OIDC context hợp lệ nào, khi End_User nhấn "Đồng ý":
1. `ConsentService.SaveConsentAsync` phải được gọi với đúng `userId`, `clientId`, và `scopes`.
2. Authorization Code phải được cấp phát.
3. Lần kiểm tra tiếp theo với cùng scopes phải trả về `RequiresConsent = false` (idempotence).

**Validates: Requirements 4.1, 4.2, 4.3, 4.5**

---

### Property CS-6: Incremental Consent — Chỉ Hỏi Scopes Mới

*Với bất kỳ* user nào đã đồng ý với tập scopes A, khi client yêu cầu tập scopes B (B ⊃ A), `ConsentService.CheckConsentAsync` phải trả về `ScopesRequiringConsent = B \ A`. Consent_Page chỉ được hiển thị các scope trong `B \ A`.

**Validates: Requirements 6.1, 6.2**

---

### Property CS-7: State Round-Trip Qua Consent Flow

*Với bất kỳ* chuỗi `state` nào trong OIDC request ban đầu, sau khi End_User đồng ý hoặc từ chối, giá trị `state` trong redirect URL phải bằng chính xác giá trị `state` ban đầu — không bị thay đổi, encode lại, hay cắt bớt.

**Validates: Requirements 4.3, 5.4**

---

## Chiến Lược Kiểm Thử

### Unit Tests (`OidcIdp.UnitTests`)

**File mới: `ConsentPageTests.cs`**

| Test | Scenario | Expected |
|---|---|---|
| `OnGetAsync_NoSession_RedirectsToLogin` | Không có session cookie | Redirect `/Login` |
| `OnGetAsync_NoConsentContext_RedirectsToLogin` | Session có nhưng không có consent context | Redirect `/Login` |
| `OnGetAsync_ValidContext_RendersPage` | Session + context hợp lệ | Render page với scopes |
| `OnGetAsync_AlreadyConsented_IssuesCodeAndRedirects` | Race condition: đã consent rồi | Issue code, redirect |
| `OnPostAllowAsync_ValidContext_SavesConsentAndIssuesCode` | User đồng ý | SaveConsent + IssueCode + Redirect |
| `OnPostAllowAsync_NoContext_RedirectsToLogin` | Không có context | Redirect `/Login` |
| `OnPostDenyAsync_ValidContext_RedirectsWithAccessDenied` | User từ chối | Redirect với `error=access_denied` |
| `OnPostDenyAsync_WithState_IncludesStateInRedirect` | Từ chối có state | State được giữ nguyên trong redirect |
| `OnPostDenyAsync_NoCodeIssued` | User từ chối | Không gọi `IssueAuthorizationCodeAsync` |

**File sửa: `LoginPageTests.cs` (bổ sung)**

| Test | Scenario | Expected |
|---|---|---|
| `OnPostAsync_ThirdPartyClient_RequiresConsent_RedirectsToConsent` | Third-party, chưa consent | Redirect `/Consent` |
| `OnPostAsync_FirstPartyClient_SkipsConsent_IssuesCode` | First-party | Issue code ngay |
| `OnPostAsync_ThirdPartyClient_AlreadyConsented_IssuesCode` | Third-party, đã consent đủ | Issue code ngay |
| `OnPostAsync_ConsentContextSavedToSession` | Third-party, cần consent | Context được lưu vào session |

### Property Tests (`OidcIdp.UnitTests/Properties/`)

**File mới: `ConsentFlowPropertyTests.cs`**

```csharp
// Feature: user-consent-screen, Property CS-1: Consent Screen Bắt Buộc Với Third-Party Client
[Property(MaxTest = 100)]
public Property ThirdPartyClient_RequiresConsent_AlwaysRedirectsToConsentPage(...)

// Feature: user-consent-screen, Property CS-2: Bỏ Qua Consent Với First-Party Client
[Property(MaxTest = 100)]
public Property FirstPartyClient_NeverRedirectsToConsentPage(...)

// Feature: user-consent-screen, Property CS-3: Bỏ Qua Consent Khi Đã Đồng Ý Đủ Scopes
[Property(MaxTest = 100)]
public Property AlreadyConsented_AlwaysIssuesCodeDirectly(...)

// Feature: user-consent-screen, Property CS-4: Từ Chối Consent → Không Cấp Code
[Property(MaxTest = 100)]
public Property DenyConsent_NeverIssuesAuthorizationCode(...)

// Feature: user-consent-screen, Property CS-5: Đồng Ý Consent → Lưu Vào DB, Cấp Code
[Property(MaxTest = 100)]
public Property AllowConsent_SavesConsentAndIssuesCode(...)

// Feature: user-consent-screen, Property CS-6: Incremental Consent — Chỉ Hỏi Scopes Mới
[Property(MaxTest = 100)]
public Property IncrementalConsent_OnlyAsksForNewScopes(...)

// Feature: user-consent-screen, Property CS-7: State Round-Trip Qua Consent Flow
[Property(MaxTest = 100)]
public Property StateParameter_PreservedThroughConsentFlow(...)
```

### Integration Tests (`OidcIdp.IntegrationTests`)

**File mới: `ConsentFlowIntegrationTests.cs`**

| Test | Scenario |
|---|---|
| `ThirdPartyFlow_ConsentRequired_ShowsConsentPage` | End-to-end: login → redirect /Consent |
| `ThirdPartyFlow_UserAllows_CompletesOidcFlow` | End-to-end: login → consent → code → token |
| `ThirdPartyFlow_UserDenies_ReturnsAccessDenied` | End-to-end: login → deny → access_denied |
| `FirstPartyFlow_SkipsConsent_CompletesOidcFlow` | End-to-end: first-party login → code ngay |
| `IncrementalConsent_OnlyNewScopesShown` | Đã consent một phần → chỉ hỏi scopes mới |
| `ConsentPersistence_SecondLogin_SkipsConsent` | Lần 2 login → không hỏi lại |

---

## Cấu Trúc File Mới / Sửa

```
src/OidcIdp.Api/
└── Pages/
    └── Auth/
        ├── Consent.cshtml          (MỚI)
        ├── Consent.cshtml.cs       (MỚI)
        └── Login.cshtml.cs         (SỬA — thêm consent check)

src/OidcIdp.Api/
└── Pages/
    └── Admin/
        ├── Clients.cshtml          (SỬA — thêm require_consent toggle)
        └── Clients.cshtml.cs       (SỬA — thêm OnPostToggleRequireConsentAsync)

src/OidcIdp.Domain/
└── Models/
    ├── OidcClient.cs               (SỬA — thêm RequireConsent field)
    └── ConsentContext.cs           (MỚI)

src/OidcIdp.Infrastructure/
└── Data/
    ├── Entities/
    │   └── ClientEntity.cs         (SỬA — thêm RequireConsent property)
    ├── Migrations/
    │   └── <timestamp>_AddRequireConsentToClients.cs  (MỚI)
    └── DatabaseSeeder.cs           (SỬA — set require_consent cho seed clients)

src/OidcIdp.Infrastructure/
└── Services/
    └── ClientRegistry.cs           (SỬA — map RequireConsent trong MapToOidcClient)

tests/OidcIdp.UnitTests/
├── ConsentPageTests.cs             (MỚI)
├── LoginPageTests.cs               (SỬA — thêm consent-related tests)
└── Properties/
    └── ConsentFlowPropertyTests.cs (MỚI)

tests/OidcIdp.IntegrationTests/
└── ConsentFlowIntegrationTests.cs  (MỚI)
```

---

## Xử Lý Lỗi

| Tình huống | Hành vi |
|---|---|
| Truy cập `/Consent` không có session | Redirect `/Login` |
| Truy cập `/Consent` không có consent context | Redirect `/Login` |
| `client_id` trong context không tồn tại | Redirect `/Login` với error message |
| `IssueAuthorizationCodeAsync` thất bại | Redirect `redirect_uri?error=server_error` |
| `SaveConsentAsync` thất bại | Redirect `redirect_uri?error=server_error` |
| OIDC context bị giả mạo (userId không khớp session) | Redirect `/Login` |

---

## Lưu Ý Triển Khai

### Session Storage cho ConsentContext

Dùng `ISession` (ASP.NET Core built-in session middleware) để lưu `ConsentContext`:

```csharp
// Program.cs — cần thêm nếu chưa có:
builder.Services.AddDistributedMemoryCache(); // hoặc Redis
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(10);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

app.UseSession(); // phải đặt trước MapRazorPages
```

Nếu dự án đã dùng Redis cho session, dùng `AddStackExchangeRedisCache` thay vì `AddDistributedMemoryCache`.

### Scope Descriptions

Scope descriptions được định nghĩa là static dictionary trong `Consent.cshtml.cs` — không cần DB hay config. Dễ mở rộng sau này.

### Backward Compatibility

- Migration dùng `DEFAULT TRUE` → tất cả client hiện có sẽ có `require_consent = true`
- Admin cần vào `/Admin/Clients` để set `require_consent = false` cho first-party clients
- `DatabaseSeeder` sẽ được cập nhật để set đúng giá trị cho seed clients
