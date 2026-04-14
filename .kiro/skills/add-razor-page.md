# Skill: Add New Razor Page

Dùng khi: "thêm trang UI mới", "tạo page X", "thêm màn hình Y"

## Quy Trình

### 1. Tạo PageModel (.cshtml.cs)
```
src/OidcIdp.Api/Pages/<PageName>.cshtml.cs
```

Cấu trúc chuẩn:
```csharp
namespace OidcIdp.Api.Pages;

public class <PageName>Model : PageModel
{
    // Inject services qua constructor
    private const string SessionCookieName = "oidc_session";

    // [BindProperty(SupportsGet = true)] cho query params
    // [BindProperty] cho form fields

    public async Task<IActionResult> OnGetAsync(CancellationToken ct = default) { }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct = default) { }
    // Thêm handlers: OnPost<HandlerName>Async nếu cần nhiều actions
}
```

### 2. Tạo View (.cshtml)
```
src/OidcIdp.Api/Pages/<PageName>.cshtml
```

Template chuẩn:
```razor
@page
@model OidcIdp.Api.Pages.<PageName>Model
@{
    ViewData["Title"] = "Tiêu đề trang";
}

<div class="w-full max-w-md">
    <!-- Tailwind CSS dark theme -->
    <!-- Dùng @* comment *@ cho Razor comments (KHÔNG dùng {{!-- --}}) -->
</div>
```

### 3. Kiểm tra _ViewImports.cshtml
Đảm bảo `Pages/_ViewImports.cshtml` có:
```razor
@using OidcIdp.Api.Pages
@addTagHelper *, Microsoft.AspNetCore.Mvc.TagHelpers
```

### 4. Thêm vào _Layout.cshtml nếu cần navigation link

### 5. Bảo vệ trang Admin (nếu là admin page)
- Đặt trong `Pages/Admin/`
- Kiểm tra role trong OnGetAsync: redirect về /Profile nếu không có quyền

### 6. Viết Unit Tests cho PageModel (BẮT BUỘC)
```
tests/OidcIdp.UnitTests/<PageName>PageTests.cs
```
- Mock tất cả injected services
- Test OnGetAsync: có session / không có session / redirect cases
- Test OnPostAsync: valid input / invalid input / error cases

### 7. Viết Integration Tests nếu page có form submit
```
tests/OidcIdp.IntegrationTests/<Feature>PageTests.cs
```

## Lưu Ý Quan Trọng
- Razor comments: `@* text *@` — KHÔNG dùng `{{!-- --}}`
- Session cookie name: `"oidc_session"` (nhất quán toàn project)
- Redirect sau login direct: `/Profile` (KHÔNG phải `/Account`)
- Redirect sau login OIDC flow: về app callback URL

## Checklist
- [ ] PageModel tạo với đúng namespace
- [ ] View tạo với Razor syntax đúng (không có Handlebars comments)
- [ ] Session check nếu page yêu cầu đăng nhập
- [ ] Unit tests cho PageModel
- [ ] Integration tests nếu cần
- [ ] `dotnet build` không lỗi
