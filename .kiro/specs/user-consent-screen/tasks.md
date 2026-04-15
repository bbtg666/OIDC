# Kế Hoạch Triển Khai: User Consent Screen

## Tổng Quan

Triển khai User Consent Screen flow cho OIDC Identity Provider. Các task được sắp xếp theo thứ tự phụ thuộc: data model → domain → infrastructure → UI → tests.

## Tasks

- [x] 1. Cập nhật Data Model — Thêm `require_consent` vào bảng `clients`
  - [x] 1.1 Cập nhật `ClientEntity` trong `src/OidcIdp.Infrastructure/Data/Entities/ClientEntity.cs`: thêm property `[Column("require_consent")] public bool RequireConsent { get; set; } = true;`
    - _Requirements: 1.1, 1.2_
  - [x] 1.2 Tạo EF Core migration `AddRequireConsentToClients`: `ALTER TABLE clients ADD COLUMN require_consent BOOLEAN NOT NULL DEFAULT TRUE`
    - Chạy: `dotnet ef migrations add AddRequireConsentToClients --project src/OidcIdp.Infrastructure --startup-project src/OidcIdp.Api --output-dir Data/Migrations`
    - _Requirements: 1.1_
  - [x] 1.3 Cập nhật `OidcClient` domain record trong `src/OidcIdp.Domain/Models/OidcClient.cs`: thêm field `bool RequireConsent = true` vào record
    - _Requirements: 1.1, 2.3_
  - [x] 1.4 Tạo `ConsentContext` record mới tại `src/OidcIdp.Domain/Models/ConsentContext.cs`: `(string UserId, string ClientId, string RedirectUri, string Scope, string? State, string? Nonce, string? CodeChallenge, string? CodeChallengeMethod)`
    - _Requirements: 2.5_

- [x] 2. Cập nhật `ClientRegistry` — Map `RequireConsent`
  - [x] 2.1 Sửa `ClientRegistry` trong `src/OidcIdp.Infrastructure/Services/ClientRegistry.cs`: cập nhật method `MapToOidcClient` (hoặc tương đương) để map `entity.RequireConsent` sang `OidcClient.RequireConsent`
    - _Requirements: 1.4_
  - [x] 2.2 Cập nhật `DatabaseSeeder` trong `src/OidcIdp.Infrastructure/Data/DatabaseSeeder.cs`: set `RequireConsent = false` cho first-party seed client, `RequireConsent = true` cho third-party seed client
    - _Requirements: 1.2_

- [x] 3. Cấu hình Session Middleware
  - [x] 3.1 Kiểm tra `Program.cs` — nếu chưa có `AddSession` / `UseSession`, thêm vào: `builder.Services.AddSession(...)` và `app.UseSession()` (đặt trước `MapRazorPages`)
    - Dùng Redis-backed session nếu `StackExchange.Redis` đã được cấu hình, hoặc `AddDistributedMemoryCache` cho dev
    - _Requirements: 2.5_

- [x] 4. Sửa `Login.cshtml.cs` — Tích Hợp Consent Check
  - [x] 4.1 Trong `OnPostAsync` của `Login.cshtml.cs`, sau khi xác thực thành công và tạo session, thêm logic:
    - Gọi `ClientRegistry.GetClientAsync(ClientId)` để lấy `client.RequireConsent`
    - Nếu `RequireConsent = true`: gọi `ConsentService.CheckConsentAsync(userId, ClientId, scopes)`
    - Nếu `RequiresConsent = true`: serialize `ConsentContext` vào `HttpContext.Session`, redirect `/Consent`
    - Nếu `RequireConsent = false` hoặc `RequiresConsent = false`: issue code ngay (behavior hiện tại)
    - _Requirements: 2.1, 2.2, 2.3, 2.4, 2.5_
  - [x] 4.2 Trong `OnGetAsync` của `Login.cshtml.cs`, xử lý SSO check tương tự: nếu có session hợp lệ và OIDC flow, kiểm tra `require_consent` + consent trước khi issue code
    - _Requirements: 2.1, 2.2, 2.3, 2.4_

- [x] 5. Tạo Razor Page `/Consent`
  - [x] 5.1 Tạo `src/OidcIdp.Api/Pages/Auth/Consent.cshtml.cs` với:
    - `OnGetAsync`: kiểm tra session → đọc `ConsentContext` từ `HttpContext.Session` → load client info → load `ScopesRequiringConsent` → render page (hoặc redirect nếu không hợp lệ / đã consent)
    - `OnPostAllowAsync`: kiểm tra session + context → `SaveConsentAsync` → `IssueAuthorizationCodeAsync` → audit log `consent_granted` → xóa context khỏi session → redirect `redirect_uri?code=...`
    - `OnPostDenyAsync`: kiểm tra session + context → audit log `consent_denied` → xóa context khỏi session → redirect `redirect_uri?error=access_denied[&state=...]`
    - Static `ScopeDescriptions` dictionary cho: `openid`, `profile`, `email`, `offline_access`
    - _Requirements: 3.1, 3.2, 3.3, 3.4, 3.5, 3.6, 4.1, 4.2, 4.3, 5.1, 5.2, 5.3, 5.4, 7.1, 7.2, 9.1, 9.2, 9.3, 9.4_
  - [x] 5.2 Tạo `src/OidcIdp.Api/Pages/Auth/Consent.cshtml` với Tailwind CSS dark theme:
    - Hiển thị tên app (`ClientName`), icon/logo placeholder
    - Danh sách scopes cần consent với icon và mô tả thân thiện
    - Nút "Cho phép" (xanh lá) và "Từ chối" (đỏ/xám) rõ ràng
    - Consistent với design của `Login.cshtml` (dark theme, card layout)
    - _Requirements: 3.1, 3.2, 3.4, 3.7_

- [x] 6. Sửa Admin UI — Thêm Toggle `require_consent`
  - [x] 6.1 Sửa `src/OidcIdp.Api/Pages/Admin/Clients.cshtml.cs`: thêm POST handler `OnPostToggleRequireConsentAsync(Guid clientDbId, bool requireConsent)` — cập nhật `client.RequireConsent` và `SaveChangesAsync`
    - _Requirements: 8.1, 8.2_
  - [x] 6.2 Sửa `src/OidcIdp.Api/Pages/Admin/Clients.cshtml`: thêm cột "Consent" vào bảng danh sách clients với toggle switch và nhãn "First-party" / "Third-party"; thêm form submit cho toggle
    - _Requirements: 8.1, 8.2, 8.3_

- [x] 7. Unit Tests — `ConsentPageTests.cs`
  - [x] 7.1 Tạo `tests/OidcIdp.UnitTests/ConsentPageTests.cs` với các test cases:
    - `OnGetAsync_NoSession_RedirectsToLogin`
    - `OnGetAsync_NoConsentContext_RedirectsToLogin`
    - `OnGetAsync_ValidContext_RendersPage`
    - `OnGetAsync_AlreadyConsented_IssuesCodeAndRedirects`
    - `OnGetAsync_InvalidUserId_RedirectsToLogin`
    - `OnPostAllowAsync_ValidContext_SavesConsentAndIssuesCode`
    - `OnPostAllowAsync_NoContext_RedirectsToLogin`
    - `OnPostAllowAsync_AuditLogConsentGranted`
    - `OnPostDenyAsync_ValidContext_RedirectsWithAccessDenied`
    - `OnPostDenyAsync_WithState_IncludesStateInRedirect`
    - `OnPostDenyAsync_NoCodeIssued`
    - `OnPostDenyAsync_AuditLogConsentDenied`
    - `OnPostDenyAsync_NoConsentSaved`
    - _Requirements: 3.5, 3.6, 4.1, 4.2, 4.3, 5.1, 5.2, 5.3, 5.4, 9.1, 9.2_
  - [x] 7.2 Bổ sung test cases vào `tests/OidcIdp.UnitTests/LoginPageTests.cs` (hoặc tạo file mới nếu chưa có):
    - `OnPostAsync_ThirdPartyClient_RequiresConsent_RedirectsToConsent`
    - `OnPostAsync_FirstPartyClient_SkipsConsent_IssuesCode`
    - `OnPostAsync_ThirdPartyClient_AlreadyConsented_IssuesCode`
    - `OnPostAsync_ConsentContextSavedToSession`
    - `OnGetAsync_SsoSession_ThirdPartyClient_RequiresConsent_RedirectsToConsent`
    - `OnGetAsync_SsoSession_FirstPartyClient_IssuesCode`
    - _Requirements: 2.1, 2.2, 2.3, 2.4, 2.5_

- [x] 8. Property Tests — `ConsentFlowPropertyTests.cs`
  - [x] 8.1 Tạo `tests/OidcIdp.UnitTests/Properties/ConsentFlowPropertyTests.cs` với 7 property tests:
    - **Property CS-1**: `ThirdPartyClient_RequiresConsent_AlwaysRedirectsToConsentPage` — với bất kỳ (user, third-party client, scopes chưa consent) nào, Login_Flow phải redirect `/Consent`
      - **Validates: Requirements 2.1, 2.2**
    - **Property CS-2**: `FirstPartyClient_NeverRedirectsToConsentPage` — với bất kỳ first-party client nào, Login_Flow không bao giờ redirect `/Consent`
      - **Validates: Requirements 2.3**
    - **Property CS-3**: `AlreadyConsented_AlwaysIssuesCodeDirectly` — với bất kỳ (user, client, scopes) đã có consent đầy đủ, Login_Flow phải issue code ngay
      - **Validates: Requirements 2.4, 6.4**
    - **Property CS-4**: `DenyConsent_NeverIssuesAuthorizationCode` — với bất kỳ context hợp lệ nào, deny không bao giờ issue code
      - **Validates: Requirements 5.1, 5.2, 5.3**
    - **Property CS-5**: `AllowConsent_SavesConsentAndIssuesCode` — với bất kỳ context hợp lệ nào, allow luôn gọi SaveConsent và IssueCode
      - **Validates: Requirements 4.1, 4.2, 4.3, 4.5**
    - **Property CS-6**: `IncrementalConsent_OnlyAsksForNewScopes` — với scopes A đã consent và scopes B ⊃ A, chỉ B\A được hỏi
      - **Validates: Requirements 6.1, 6.2**
    - **Property CS-7**: `StateParameter_PreservedThroughConsentFlow` — với bất kỳ state string nào, state được giữ nguyên qua toàn bộ flow
      - **Validates: Requirements 4.3, 5.4**
    - Mỗi property chạy tối thiểu 100 iterations (`MaxTest = 100`)
    - _Requirements: 2.1, 2.2, 2.3, 2.4, 4.1, 4.2, 4.3, 4.5, 5.1, 5.2, 5.3, 5.4, 6.1, 6.2, 6.4_

- [x] 9. Integration Tests — `ConsentFlowIntegrationTests.cs`
  - [x] 9.1 Tạo `tests/OidcIdp.IntegrationTests/ConsentFlowIntegrationTests.cs` với Testcontainers (PostgreSQL + Redis):
    - `ThirdPartyFlow_ConsentRequired_LoginRedirectsToConsent`: login với third-party client → response redirect đến `/Consent`
    - `ThirdPartyFlow_UserAllows_CompletesOidcFlow`: login → GET /Consent → POST allow → nhận code → exchange token
    - `ThirdPartyFlow_UserDenies_ReturnsAccessDenied`: login → GET /Consent → POST deny → redirect với `error=access_denied`
    - `FirstPartyFlow_SkipsConsent_CompletesOidcFlow`: login với first-party client → nhận code ngay, không qua /Consent
    - `IncrementalConsent_OnlyNewScopesShown`: consent một phần → login lại với scopes mở rộng → chỉ scopes mới được hỏi
    - `ConsentPersistence_SecondLogin_SkipsConsent`: đồng ý lần 1 → login lần 2 → không hiển thị consent screen
    - _Requirements: 2.1, 2.2, 2.3, 2.4, 4.1, 4.2, 4.3, 5.1, 5.2, 5.3, 6.1, 6.2, 6.4_

- [x] 10. Checkpoint — Đảm Bảo Tất Cả Tests Pass
  - Chạy `dotnet build OidcIdp.sln` — đảm bảo không có lỗi build
  - Chạy `dotnet test tests/OidcIdp.UnitTests` — đảm bảo tất cả unit tests và property tests pass
  - Chạy `dotnet test tests/OidcIdp.IntegrationTests` — đảm bảo integration tests pass (yêu cầu Docker)
  - Kiểm tra thủ công: login với third-party client → consent screen hiển thị → đồng ý → nhận code; login với first-party client → không hiển thị consent screen

## Notes

- `IConsentService`, `ConsentService`, và bảng `consents` đã có sẵn — không cần tạo mới
- Migration dùng `DEFAULT TRUE` để backward compatible với clients hiện có
- `ConsentContext` được lưu trong `ISession` (JSON serialized) với key `"consent_context"`
- Nếu `ISession` chưa được cấu hình trong `Program.cs`, task 3.1 phải được hoàn thành trước task 4 và 5
- Property tests dùng Moq để mock `IConsentService`, `IClientRegistry`, `IAuthorizationService`, `IAuditLogger`
- Integration tests dùng Testcontainers — yêu cầu Docker đang chạy
